using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MortgageJourney.Api.Controllers;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageIntakeAgentTests
{
    [Fact]
    public async Task Interpret_ExtractsSeveralFieldsWithoutWritingApplicationData()
    {
        var model = new FakeModel("""
            {
              "intent":"provide_data",
              "reply":"",
              "requiresConfirmation":false,
              "updates":[
                {"field":"kinnisvara_tyyp","value":"Korter"},
                {"field":"asukoht","value":"Tallinn"},
                {"field":"kinnisvara_ostu_muugi_hind","value":"200000"},
                {"field":"omafinantseering","value":"20%"},
                {"field":"igakuine_netosissetulek","value":"3200"}
              ]
            }
            """);
        var controller = new MortgageIntakeAgentController(
            model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(
            new MortgageIntakeRequest
            {
                Message = "Ostan Tallinnas korteri 200k, mul on 20% sisse ja teenin 3200.",
                Language = "et"
            }, CancellationToken.None);

        var value = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data", value.Intent);
        Assert.Equal(5, value.Updates.Count);
        Assert.False(value.RequiresConfirmation);
        Assert.Equal("20%", value.Updates.Single(u => u.Field == "omafinantseering").Value);
        Assert.Single(model.Calls);
        Assert.Single(model.Calls[0].Tools);
        Assert.Equal("interpret_mortgage_input", model.Calls[0].Tools[0].Name);
        Assert.DoesNotContain("submit_application", model.Calls[0].Tools.Select(t => t.Name));
    }

    [Fact]
    public async Task Interpret_ExistingValueChangesRequireExplicitConfirmation()
    {
        var controller = new MortgageIntakeAgentController(
            new FakeModel("""{"intent":"provide_data","reply":"","requiresConfirmation":false,"updates":[{"field":"igakuine_netosissetulek","value":"3200"}]}"""),
            NullLogger<MortgageIntakeAgentController>.Instance);
        var response = await controller.Interpret(
            new MortgageIntakeRequest
            {
                Message = "My monthly income is 3200 now",
                Language = "en",
                CurrentFields = new Dictionary<string, string>
                {
                    ["igakuine_netosissetulek"] = "2500"
                }
            }, CancellationToken.None);
        Assert.True(Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(response.Result).Value).RequiresConfirmation);
    }

    [Fact]
    public async Task Interpret_QuestionsNeverChangeFieldsEvenIfModelSuggestsThem()
    {
        var controller = new MortgageIntakeAgentController(
            new FakeModel("""{"intent":"question","reply":"What is Euribor?","requiresConfirmation":false,"updates":[{"field":"omafinantseering","value":"30000"}]}"""),
            NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(
            new MortgageIntakeRequest { Message = "What is Euribor?", Language = "en" },
            CancellationToken.None);
        Assert.Empty(Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value).Updates);
    }

    [Fact]
    public async Task Interpret_RejectsUnrelatedOrOutOfRangeFieldsFromUntrustedModel()
    {
        var controller = new MortgageIntakeAgentController(
            new FakeModel("""{"intent":"provide_data","reply":"","requiresConfirmation":false,"updates":[{"field":"isikukood","value":"not allowed"},{"field":"kinnisvara_ostu_muugi_hind","value":"0"},{"field":"praegused_laenumaksed","value":"0"}]}"""),
            NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(
            new MortgageIntakeRequest { Message = "No loans.", Language = "en" },
            CancellationToken.None);
        var update = Assert.Single(Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value).Updates);
        Assert.Equal("praegused_laenumaksed", update.Field);
        Assert.Equal("0", update.Value);
    }

    [Fact]
    public async Task GrossSalaryAsNetIncomeIsRejectedBeforeModelIsCalled()
    {
        var model = new FakeModel("""{"intent":"provide_data","reply":"","requiresConfirmation":false,"updates":[{"field":"igakuine_netosissetulek","value":"3500"}]}""");
        var controller = new MortgageIntakeAgentController(
            model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(new MortgageIntakeRequest
        {
            Language = "et",
            Message = "Eelmisel aastal mul oli 3000. Nüüd on 3500 brutto."
        }, CancellationToken.None);
        var response = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("unclear", response.Intent);
        Assert.Empty(response.Updates);
        Assert.Contains("netopalk", response.Reply);
        Assert.Empty(model.Calls);
    }

    [Fact]
    public async Task HypotheticalProducesReadOnlyProposals()
    {
        var model = new FakeModel("""{"intent":"hypothetical","reply":"","requiresConfirmation":false,"updates":[{"field":"laenu_tahtaeg_aastates","value":"30"}]}""");
        var controller = new MortgageIntakeAgentController(
            model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(new MortgageIntakeRequest
        {
            Language = "en",
            Message = "What if I took the same loan for 30 years?"
        }, CancellationToken.None);
        var response = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("hypothetical", response.Intent);
        Assert.Single(response.Updates);
        Assert.False(response.RequiresConfirmation);
    }

    [Theory]
    [InlineData("350k", "et")]
    [InlineData("350k on minu palk", "et")]
    [InlineData("netosissetulek 3000000", "et")]
    public async Task InvalidIncomeIsExplainedInsteadOfRepeatedlyAsked(string message, string language)
    {
        var model = new FakeModel("""{"intent":"unclear","reply":"Repeat","requiresConfirmation":false,"updates":[]}""");
        var controller = new MortgageIntakeAgentController(model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(new MortgageIntakeRequest {
            Message = message, Language = language, ExpectedField = "igakuine_netosissetulek"
        }, CancellationToken.None);
        var response = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("unclear", response.Intent);
        Assert.Contains("100 000", response.Reply);
        Assert.Empty(response.Updates);
        Assert.Empty(model.Calls);
    }

    [Theory]
    [InlineData("3500")]
    [InlineData("netopalk 3500")]
    public async Task IncomeAnswerIsUnderstoodWithoutRepeatingQuestions(string message)
    {
        var model = new FakeModel("""{"intent":"unclear","reply":"Please repeat","requiresConfirmation":false,"updates":[]}""");
        var controller = new MortgageIntakeAgentController(model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(new MortgageIntakeRequest {
            Message = message, Language = "et", ExpectedField = "igakuine_netosissetulek"
        }, CancellationToken.None);
        var response = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data", response.Intent);
        Assert.False(response.RequiresConfirmation);
        Assert.Equal("3500", Assert.Single(response.Updates).Value);
        Assert.Empty(model.Calls);
    }

    [Fact]
    public async Task SmallIncomeRequiresExplicitApproval()
    {
        var model = new FakeModel("""{"intent":"unclear","reply":"Repeat","requiresConfirmation":false,"updates":[]}""");
        var controller = new MortgageIntakeAgentController(model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(new MortgageIntakeRequest {
            Message = "350", Language = "et", ExpectedField = "igakuine_netosissetulek"
        }, CancellationToken.None);
        var response = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(response.RequiresConfirmation);
        Assert.Equal("350", Assert.Single(response.Updates).Value);
    }

    [Fact]
    public async Task HousePartRequiresLegalTypeClarification()
    {
        var model = new FakeModel("""{"intent":"provide_data","reply":"","requiresConfirmation":false,"updates":[{"field":"kinnisvara_tyyp","value":"Maja"}]}""");
        var controller = new MortgageIntakeAgentController(model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(new MortgageIntakeRequest {
            Message = "See on majaosa", Language = "et", ExpectedField = "kinnisvara_tyyp"
        }, CancellationToken.None);
        var response = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("unclear", response.Intent);
        Assert.Empty(response.Updates);
        Assert.Contains("korter", response.Reply);
        Assert.Empty(model.Calls);
    }

    [Fact]
    public async Task DollarIncomeIsNotAutomaticallyConvertedToEuros()
    {
        var model = new FakeModel("""{"intent":"provide_data","reply":"","requiresConfirmation":false,"updates":[]}""");
        var controller = new MortgageIntakeAgentController(model, NullLogger<MortgageIntakeAgentController>.Instance);
        var result = await controller.Interpret(new MortgageIntakeRequest {
            Message = "350k$", Language = "et", ExpectedField = "igakuine_netosissetulek"
        }, CancellationToken.None);
        var response = Assert.IsType<MortgageIntakeResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("unclear", response.Intent);
        Assert.Contains("dollar", response.Reply);
        Assert.Empty(model.Calls);
    }

    private sealed class FakeModel(string arguments) : IMortgageGuidanceModelClient
    {
        public List<(IReadOnlyList<MortgageGuidanceInputItem> Input,
            IReadOnlyList<MortgageGuidanceToolDefinition> Tools)> Calls { get; } = [];

        public Task<MortgageGuidanceModelResponse> CreateResponseAsync(
            string instructions,
            IReadOnlyList<MortgageGuidanceInputItem> input,
            IReadOnlyList<MortgageGuidanceToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            Calls.Add((input, tools));
            return Task.FromResult(new MortgageGuidanceModelResponse(
                null,
                [new MortgageGuidanceToolCall("test-call-id", "interpret_mortgage_input", arguments)]));
        }
    }
}
