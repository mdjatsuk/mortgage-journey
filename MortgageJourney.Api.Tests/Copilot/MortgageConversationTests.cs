using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MortgageJourney.Api.Controllers;
using MortgageJourney.Api.Services;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class MortgageConversationTests
{
    [Fact]
    public async Task FollowUpGetsPriorDialogueAndPendingWhatIfField()
    {
        var model = new FakeModel(
            """{"intent":"clarify","reply":"Kui palju soovid sisse maksta?","requiresConfirmation":false,"pendingField":"omafinantseering","updates":[],"termAlternatives":[],"targetMonthlyPayment":null}""",
            """{"intent":"clarify","reply":"Selge.","requiresConfirmation":false,"pendingField":null,"updates":[],"termAlternatives":[],"targetMonthlyPayment":null}""");
        var memory = new MortgageConversationMemory();
        var controller = new MortgageConversationController(model, null!, null!, memory,
            NullLogger<MortgageConversationController>.Instance);
        var id = Guid.NewGuid();
        var one = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = id, Message = "Aga kui ma maksaksin rohkem sisse?", Language = "et"
        }, CancellationToken.None);
        Assert.Equal("clarify", Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(one.Result).Value).Intent);

        var two = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = id, Message = "60 tuhat", Language = "et"
        }, CancellationToken.None);
        var reply = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(two.Result).Value);
        Assert.Equal("what_if", reply.Intent);
        Assert.Empty(reply.Updates);
        using var context = JsonDocument.Parse(model.Contexts[1]);
        Assert.Equal("omafinantseering",
            context.RootElement.GetProperty("pendingWhatIfField").GetString());
        var history = context.RootElement.GetProperty("history").EnumerateArray().ToArray();
        Assert.Contains(history, item =>
            item.GetProperty("content").GetString()!.Contains("rohkem sisse"));
    }

    [Fact]
    public async Task ModelCannotWritePersonalFieldsOrChangeKnownDataWithoutConfirmation()
    {
        var model = new FakeModel(
            """{"intent":"provide_data","reply":"Sain aru.","requiresConfirmation":false,"pendingField":null,"updates":[{"field":"isikukood","value":"ignored"},{"field":"igakuine_netosissetulek","value":"3500"}],"termAlternatives":[],"targetMonthlyPayment":null}""");
        var controller = new MortgageConversationController(model, null!, null!,
            new MortgageConversationMemory(), NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Message = "Minu netopalk on nüüd 3500 €", Language = "et",
            CurrentFields = new Dictionary<string,string> { ["igakuine_netosissetulek"] = "3000" }
        }, CancellationToken.None);
        var answer = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(answer.RequiresConfirmation);
        Assert.Equal("igakuine_netosissetulek", Assert.Single(answer.Updates).Field);
    }

    [Fact]
    public async Task RelativeIncomeIncreaseUsesConfirmedBaselineAndNeedsConfirmation()
    {
        var model = new FakeModel(
            """{"intent":"provide_data","reply":"Selge.","requiresConfirmation":false,"pendingField":null,"updates":[{"field":"igakuine_netosissetulek","value":"500","operation":"increase"}],"termAlternatives":[],"targetMonthlyPayment":null}""");
        var controller = new MortgageConversationController(model, null!, null!,
            new MortgageConversationMemory(), NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Language = "et",
            Message = "Aga kui mu netopalk oleks 500 euro võrra suurem?",
            CurrentFields = new Dictionary<string,string> { ["igakuine_netosissetulek"] = "3200" }
        }, CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(response.RequiresConfirmation);
        Assert.Equal("3700", Assert.Single(response.Updates).Value);
    }

    [Fact]
    public async Task GuestChatRefusesIdentityNumbersBeforeCallingModel()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model, null!, null!,
            new MortgageConversationMemory(), NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Message = "My personal code is 48901010001", Language = "en"
        }, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(model.Contexts);
    }

    [Theory]
    [InlineData("netosissetulek 3000000")]
    [InlineData("350k")]
    public async Task OutOfRangeIncomeRejectedBeforeCallingModel(string text)
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            ExpectedField="igakuine_netosissetulek",Message=text
        },CancellationToken.None);
        var answer = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",answer.Intent);
        Assert.Contains("100 000",answer.Reply);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task GrossSalaryIsNotStoredAsNetIncome()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            ExpectedField="igakuine_netosissetulek",
            Message="Eelmisel aastal 3000, nüüd on 3500 brutto"
        },CancellationToken.None);
        var answer = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",answer.Intent);
        Assert.Empty(answer.Updates);
        Assert.Contains("Brutopalk",answer.Reply);
        Assert.Empty(model.Contexts);
    }

    [Theory]
    [InlineData("maja","Maja")]
    [InlineData("Maja","Maja")]
    [InlineData("Korter","Korter")]
    [InlineData("Ridaelamu","Ridaelamu")]
    public async Task ClearPropertyTypeDoesNotAskAgain(string message,string expected)
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            ExpectedField="kinnisvara_tyyp",Message=message
        },CancellationToken.None);
        var answer = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",answer.Intent);
        Assert.Equal(expected,Assert.Single(answer.Updates).Value);
        Assert.False(answer.RequiresConfirmation);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task ChangingFromApartmentToHouseRequiresOneConfirmation()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            ExpectedField="asukoht",Message="Maja",
            CurrentFields=new Dictionary<string,string> { ["kinnisvara_tyyp"]="Korter" }
        },CancellationToken.None);
        var answer = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(answer.RequiresConfirmation);
        Assert.Equal("Maja",Assert.Single(answer.Updates).Value);
        Assert.Empty(model.Contexts);
    }

    [Theory]
    [InlineData("I'd like to buy a house", "Maja")]
    [InlineData("id like to buy a house", "Maja")]
    [InlineData("I want to buy an apartment", "Korter")]
    [InlineData("Soovin osta maja", "Maja")]
    public async Task ShortHousePurchaseStatementRecordsTypeWithoutRepeatingQuestion(string message, string type)
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var response = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Language = "en",
            ExpectedField = "kinnisvara_ostu_muugi_hind", Message = message
        },CancellationToken.None);
        var result = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal("provide_data",result.Intent);
        Assert.False(result.RequiresConfirmation);
        Assert.Equal("kinnisvara_tyyp",Assert.Single(result.Updates).Field);
        Assert.Equal(type,Assert.Single(result.Updates).Value);
        Assert.Empty(model.Contexts);
    }

    [Theory]
    [InlineData("30 years", "30")]
    [InlineData("10 years", "10")]
    [InlineData("25 aastat", "25")]
    public async Task ShortLoanTermAnswerIsSavedNotMistakenForWhatIf(string message, string years)
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var response = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Language = "en",
            ExpectedField = "laenu_tahtaeg_aastates", Message = message,
            CurrentFields = new Dictionary<string,string>
            {
                ["kinnisvara_ostu_muugi_hind"] = "300000",
                ["omafinantseering"] = "120000",
            }
        },CancellationToken.None);
        var result = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal("provide_data",result.Intent);
        Assert.Null(result.Simulation);
        Assert.Equal(years,Assert.Single(result.Updates).Value);
        Assert.Equal("laenu_tahtaeg_aastates",Assert.Single(result.Updates).Field);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task InitialSentenceCapturesHouseEvenWhenModelOnlyExtractsPrice()
    {
        var model = new FakeModel(
            """{"intent":"provide_data","reply":"Sain aru.","requiresConfirmation":false,"pendingField":null,"updates":[{"field":"kinnisvara_ostu_muugi_hind","value":"300000"}],"termAlternatives":[],"targetMonthlyPayment":null}""");
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            Message="Ma tahan osta maja, mis on umbes 300k eurot"
        },CancellationToken.None);
        var answer = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Contains(answer.Updates,x=>x.Field=="kinnisvara_tyyp" && x.Value=="Maja");
        Assert.Contains(answer.Updates,x=>x.Field=="kinnisvara_ostu_muugi_hind" && x.Value=="300000");
    }

    [Theory]
    [InlineData("what if i icnrese down payment by 100k")]
    [InlineData("What if I increase my down payment by 100k?")]
    public async Task ExplicitDepositIncreaseIsRelativeAndNeverWritesOriginal(string message)
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="en", Message=message,
            CurrentFields=new Dictionary<string,string> {
                ["kinnisvara_ostu_muugi_hind"]="250000",
                ["omafinantseering"]="62500",
            }
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",response.Intent); // Scenario must be created before simulation
        Assert.Contains("162500",response.Reply);
        Assert.Contains("62500",response.Reply);
        Assert.Empty(response.Updates);
        Assert.Empty(model.Contexts);
    }

    [Theory]
    [InlineData("it is a house, price sth around 250k-300k")]
    [InlineData("price sth around 250k-300k")]
    public async Task PriceRangeIsRecognizedAndAsksWhichBudgetToStartWith(string message)
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="en",Message=message,
            ExpectedField="kinnisvara_ostu_muugi_hind",
            CurrentFields=new Dictionary<string,string> {
                ["igakuine_netosissetulek"]="3000"
            }
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",response.Intent);
        Assert.Contains("250000",response.Reply);
        Assert.Contains("300000",response.Reply);
        Assert.Empty(response.Updates);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task EnglishCompoundMessageExtractsPriceAndIncomeTogether()
    {
        var model = new FakeModel(
            """{"intent":"provide_data","reply":"Got it.","requiresConfirmation":false,"pendingField":null,"updates":[{"field":"kinnisvara_ostu_muugi_hind","value":"300000","operation":"set"},{"field":"igakuine_netosissetulek","value":"5000","operation":"set"}],"termAlternatives":[],"targetMonthlyPayment":null}""");
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="en",
            ExpectedField="kinnisvara_ostu_muugi_hind",
            Message="Home price is 300k and my monthly net income is 5000"
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.Contains(response.Updates,x=>x.Field=="kinnisvara_ostu_muugi_hind" && x.Value=="300000");
        Assert.Contains(response.Updates,x=>x.Field=="igakuine_netosissetulek" && x.Value=="5000");
        Assert.Single(model.Contexts);
    }

    [Fact]
    public async Task EnglishSingleNamedPriceStillUsesSafeDeterministicShortcut()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="en",
            Message="My home price is 300k"
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.Equal("300000",Assert.Single(response.Updates).Value);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task ConversationPlannerFollowUpIsPreservedInNextTurnContext()
    {
        var model = new FakeModel(
            """{"intent":"provide_data","reply":"Thanks — that gives us a place to start.","requiresConfirmation":false,"pendingField":null,"updates":[{"field":"igakuine_netosissetulek","value":"3000","operation":"set"}],"termAlternatives":[],"targetMonthlyPayment":null,"followUp":"Would you prefer to explore a comfortable monthly payment or first look at home prices?","followUpField":null}""",
            """{"intent":"clarify","reply":"Let's look at a comfortable payment first.","requiresConfirmation":false,"pendingField":null,"updates":[],"termAlternatives":[],"targetMonthlyPayment":null,"followUp":"What monthly payment feels manageable?","followUpField":null}""");
        var controller = new MortgageConversationController(model, null!, null!,
            new MortgageConversationMemory(), NullLogger<MortgageConversationController>.Instance);
        var session = Guid.NewGuid();
        var first = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = session, Language = "en",             Message = "My net monthly income is 3k"
        }, CancellationToken.None);
        var firstTurn = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(first.Result).Value);
        Assert.Equal("igakuine_netosissetulek", Assert.Single(firstTurn.Updates).Field);
        Assert.Contains("comfortable monthly payment", firstTurn.FollowUp);

        var second = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = session, Language = "en", Message = "Let's start with monthly payments",
            CurrentFields = new Dictionary<string,string> { ["igakuine_netosissetulek"] = "3000" }
        }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(second.Result);
        using var context = JsonDocument.Parse(model.Contexts[1]);
        var history = context.RootElement.GetProperty("history").EnumerateArray().ToArray();
        Assert.Contains(history, turn =>
            turn.GetProperty("role").GetString() == "assistant" &&
            turn.GetProperty("content").GetString()!.Contains("comfortable monthly payment"));
    }

    [Fact]
    public async Task RangeIsTreatedAsNegotiableBudgetAndNotSilentlySaved()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model, null!, null!,
            new MortgageConversationMemory(), NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Language = "en",
            ExpectedField = "kinnisvara_ostu_muugi_hind",
            Message = "I am looking at houses in the 250k-300k range"
        }, CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify", response.Intent);
        Assert.Empty(response.Updates);
        Assert.Contains("250000", response.Reply);
        Assert.Contains("300000", response.Reply);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task RelativeDownPaymentIsAddedToKnownAmountWithoutSilentMutation()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model, null!, null!,
            new MortgageConversationMemory(), NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Language = "en",
            Message = "What if I increase my down payment by 100k?",
            CurrentFields = new Dictionary<string,string>
            {
                ["omafinantseering"] = "62500",
                ["kinnisvara_ostu_muugi_hind"] = "250000"
            }
        }, CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify", response.Intent); // No current scenario to simulate yet.
        Assert.Contains("162500", response.Reply);
        Assert.Empty(response.Updates);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task AmbiguousSalaryIsNotSilentlySavedAsNet()
    {
        var model = new FakeModel(
            """{"intent":"provide_data","reply":"Noted.","requiresConfirmation":false,"pendingField":null,"updates":[{"field":"igakuine_netosissetulek","value":"3000","operation":"set"}],"termAlternatives":[],"targetMonthlyPayment":null,"followUp":null,"followUpField":null,"suggestedReplies":[]}""");
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId=Guid.NewGuid(),Language="en",Message="My salary is about 3000 a month"
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",response.Intent);
        Assert.Empty(response.Updates);
        Assert.Contains("after tax",response.Reply);
    }

    [Fact]
    public async Task ComfortableMonthlyBudgetIsAConversationPreferenceNotIncome()
    {
        var model = new FakeModel(
            """{"intent":"clarify","reply":"We can use that as your comfort ceiling.","requiresConfirmation":false,"pendingField":null,"updates":[],"termAlternatives":[],"targetMonthlyPayment":900,"followUp":"Shall we compare shorter and longer loan terms?","followUpField":null,"suggestedReplies":["Compare terms"]}""");
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId=Guid.NewGuid(),Language="en",Message="Not more than 900 euros per month",
            CurrentFields=new Dictionary<string,string> { ["igakuine_netosissetulek"]="3000" },
            PreferredMonthlyPayment=900m
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Empty(response.Updates);
        Assert.Equal(900m,response.TargetMonthlyPayment);
        Assert.Equal("Compare terms",Assert.Single(response.SuggestedReplies!));
        using var context = JsonDocument.Parse(Assert.Single(model.Contexts));
        Assert.Equal(900m, context.RootElement.GetProperty("preferredMonthlyPayment").GetDecimal());
    }

    [Fact]
    public async Task ExcessivelyLongPlannerExplanationsAreCompacted()
    {
        var longReply = string.Join(" ", Enumerable.Repeat(
            "Mortgage offers involve interest rates, principal and financial tradeoffs.", 30));
        var payload = JsonSerializer.Serialize(new
        {
            intent = "clarify", reply = longReply, requiresConfirmation = false,
            pendingField = (string?)null, updates = Array.Empty<object>(),
            termAlternatives = Array.Empty<int>(), targetMonthlyPayment = (decimal?)null,
            followUp = (string?)null, followUpField = (string?)null,
            suggestedReplies = Array.Empty<string>()
        });
        var model = new FakeModel(payload);
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId=Guid.NewGuid(),Language="en",Message="Please explain interest rates"
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(response.Reply.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 65);
    }

    [Fact]
    public async Task DoubleDownPaymentDoesNotBecomeAnApplicationChange()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            Message="mis juhtub kui minu sissemakse on kaks korda suurem",
            CurrentFields=new Dictionary<string,string> { ["omafinantseering"]="45000" }
        },CancellationToken.None);
        var answer = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",answer.Intent);
        Assert.Contains("90000",answer.Reply);
        Assert.Empty(answer.Updates);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task InitialSentenceKeepsTallinnAndApartmentEvenIfModelOnlyExtractsPrice()
    {
        var model = new FakeModel(
            """{"intent":"provide_data","reply":"Please confirm.","requiresConfirmation":true,"pendingField":null,"updates":[{"field":"kinnisvara_ostu_muugi_hind","value":"220000","operation":"set"}],"termAlternatives":[],"targetMonthlyPayment":null}""");
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(), Language="et",
            Message="Soovin osta Tallinnas 220 000 € korteri"
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.False(response.RequiresConfirmation);
        Assert.Contains(response.Updates,x => x.Field=="kinnisvara_ostu_muugi_hind" && x.Value=="220000");
        Assert.Contains(response.Updates,x => x.Field=="asukoht" && x.Value=="Tallinn");
        Assert.Contains(response.Updates,x => x.Field=="kinnisvara_tyyp" && x.Value=="Korter");
    }

    [Fact]
    public async Task ExplicitPropertyCorrectionRequiresSingleActionableConfirmation()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            Message="ma siiski tahan mitte ridaelamu vaid maja",
            ExpectedField="igakuine_netosissetulek",
            CurrentFields=new Dictionary<string,string> { ["kinnisvara_tyyp"]="Ridaelamu" }
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.True(response.RequiresConfirmation);
        Assert.Equal("Maja",Assert.Single(response.Updates).Value);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task ImplausibleWhatIfDepositIsExplainedBeforeModelCall()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            Message="mis juhtub kui ma muudan sissemakse 400000 eur",
            CurrentFields=new Dictionary<string,string> {
                ["kinnisvara_ostu_muugi_hind"]="220000",
                ["omafinantseering"]="33000"
            }
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",response.Intent);
        Assert.Contains("220000",response.Reply);
        Assert.Contains("400000",response.Reply);
        Assert.Empty(response.Updates);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task TallinnLocationDoesNotNeedModelConfirmation()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et", ExpectedField="asukoht",
            Message="Tallinn"
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.False(response.RequiresConfirmation);
        Assert.Equal("Tallinn",Assert.Single(response.Updates).Value);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task Short4kAnswerToIncomeQuestionIsStoredWithoutMoreConfirmation()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",ExpectedField="igakuine_netosissetulek",
            Message="4k",CurrentFields=new Dictionary<string,string> {
                ["kinnisvara_ostu_muugi_hind"]="300000", ["omafinantseering"]="40000"
            }
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.Equal("4000",Assert.Single(response.Updates).Value);
        Assert.False(response.RequiresConfirmation);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task ExplicitPriceCorrectionOverridesPriorWhatIfContext()
    {
        var model = new FakeModel(
            """{"intent":"clarify","reply":"Kui suur oleks sissemakse?","requiresConfirmation":false,"pendingField":"omafinantseering","updates":[],"termAlternatives":[],"targetMonthlyPayment":null}""");
        var memory = new MortgageConversationMemory();
        var controller = new MortgageConversationController(model,null!,null!,memory,
            NullLogger<MortgageConversationController>.Instance);
        var session = Guid.NewGuid();
        var context = new Dictionary<string,string> {
            ["kinnisvara_ostu_muugi_hind"]="600000",
            ["omafinantseering"]="40000"
        };
        await controller.Turn(new ConversationTurnRequest {
            SessionId=session,Language="et",
            Message="Mis siis kui sissemakse muutuks?",CurrentFields=context
        },CancellationToken.None);
        var correction = await controller.Turn(new ConversationTurnRequest {
            SessionId=session,Language="et",
            Message="ei, minu kodu maksab 100k",CurrentFields=context
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(correction.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.True(response.RequiresConfirmation);
        Assert.Equal("kinnisvara_ostu_muugi_hind",Assert.Single(response.Updates).Field);
        Assert.Equal("100000",Assert.Single(response.Updates).Value);
        Assert.Null(response.Simulation);
        Assert.Single(model.Contexts);
    }

    [Theory]
    [InlineData("600000k eur")]
    [InlineData("600000k")]
    public async Task HugeShorthandIsNeverTruncatedToSmallerHousePrice(string message)
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",Message=message,
            CurrentFields=new Dictionary<string,string> {
                ["kinnisvara_ostu_muugi_hind"]="100000"
            }
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",response.Intent);
        Assert.Empty(response.Updates);
        Assert.Contains("600",response.Reply);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task ExplicitPriceInFullSentenceIsNotWhatIfEvenAfterOffers()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",
            Message="kinnisvara ostu-müügi hind on 100000 eurot",
            CurrentFields=new Dictionary<string,string> {
                ["kinnisvara_ostu_muugi_hind"]="600000"
            }, ScenarioId=Guid.NewGuid()
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("provide_data",response.Intent);
        Assert.Equal("100000",Assert.Single(response.Updates).Value);
        Assert.Null(response.Simulation);
        Assert.Empty(model.Contexts);
    }

    [Fact]
    public async Task BareAmountAfterCompletedScenarioAsksWhichFieldInsteadOfAssumingWhatIf()
    {
        var model = new FakeModel();
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest {
            SessionId=Guid.NewGuid(),Language="et",Message="600000",
            CurrentFields=new Dictionary<string,string> {
                ["kinnisvara_ostu_muugi_hind"]="300000",
                ["omafinantseering"]="40000",
                ["igakuine_netosissetulek"]="4000"
            }
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("clarify",response.Intent);
        Assert.Empty(response.Updates);
        Assert.Contains("kodu hinda",response.Reply);
        Assert.Empty(model.Contexts);
    }

    [Theory]
    [MemberData(nameof(BilingualNaturalPhrasingCases))]
    public async Task NaturalPhrasingsUseStructuredValuesOrAskForClarification(
        string language, string message, string? expectedQuestionField,
        string? proposedField, string? proposedValue, string intent,
        string? expectedField, string? expectedValue)
    {
        var proposed = proposedField is null
            ? Array.Empty<(string Field,string Value)>()
            : [(proposedField, proposedValue!)];
        var model = new FakeModel(ModelResponse(intent, proposed));
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        var result = await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Language = language, Message = message,
            ExpectedField = expectedQuestionField
        },CancellationToken.None);
        var response = Assert.IsType<ConversationTurnResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);

        Assert.Equal(intent,response.Intent);
        if (expectedField is null)
            Assert.Empty(response.Updates);
        else
        {
            Assert.Contains(response.Updates,update =>
                update.Field == expectedField && update.Value == expectedValue);
            Assert.All(response.Updates,update =>
                Assert.True(update.Field == expectedField ||
                    (expectedField == "kinnisvara_ostu_muugi_hind" &&
                     update.Field == "kinnisvara_tyyp")));
        }
    }

    public static IEnumerable<object?[]> BilingualNaturalPhrasingCases()
    {
        yield return ["en","I make about 3k a month",null,"igakuine_netosissetulek","3000","clarify",null,null];
        yield return ["en","My salary is 3000 after tax",null,"igakuine_netosissetulek","3000","clarify",null,null];
        yield return ["en","I take home about 3k per month",null,"igakuine_netosissetulek","3000","provide_data","igakuine_netosissetulek","3000"];
        yield return ["en","My net pay is 3 000 € a month",null,"igakuine_netosissetulek","3000","provide_data","igakuine_netosissetulek","3000"];
        yield return ["en","I earn €3,000 monthly after taxes",null,"igakuine_netosissetulek","3000","provide_data","igakuine_netosissetulek","3000"];
        yield return ["en","We are two people buying",null,"kaastaotleja","true","provide_data","kaastaotleja","true"];
        yield return ["en","We'd apply together",null,"kaastaotleja","true","provide_data","kaastaotleja","true"];
        yield return ["en","I have 40 grand saved",null,"omafinantseering","40000","clarify",null,null];
        yield return ["en","I want to use 40 grand for my down payment",null,"omafinantseering","40000","provide_data","omafinantseering","40000"];
        yield return ["en","around 250k","kinnisvara_ostu_muugi_hind","kinnisvara_ostu_muugi_hind","250000","provide_data","kinnisvara_ostu_muugi_hind","250000"];
        yield return ["en","The flat costs about 250k",null,"kinnisvara_ostu_muugi_hind","250000","provide_data","kinnisvara_ostu_muugi_hind","250000"];
        yield return ["en","A home in the 250k to 300k range",null,"kinnisvara_ostu_muugi_hind","250000","clarify",null,null];
        yield return ["en","25 years","laenu_tahtaeg_aastates","laenu_tahtaeg_aastates","25","provide_data","laenu_tahtaeg_aastates","25"];
        yield return ["en","I'd prefer a 25-year mortgage",null,"laenu_tahtaeg_aastates","25","provide_data","laenu_tahtaeg_aastates","25"];
        yield return ["en","Not sure yet",null,null,null,"clarify",null,null];
        yield return ["en","I don't know how much I can afford",null,null,null,"clarify",null,null];
        yield return ["en","My annual take-home is 50k",null,"igakuine_netosissetulek","50000","clarify",null,null];
        yield return ["en","I earn between 3k and 4k a month after tax",null,"igakuine_netosissetulek","3000","clarify",null,null];
        yield return ["en","We are buying a flat around 250k",null,"kinnisvara_ostu_muugi_hind","250000","provide_data","kinnisvara_ostu_muugi_hind","250000"];
        yield return ["en","My gross salary is 3000 per month",null,"igakuine_netosissetulek","3000","clarify",null,null];
        yield return ["et","Saan kuus kätte umbes 3000 eurot",null,"igakuine_netosissetulek","3000","provide_data","igakuine_netosissetulek","3000"];
        yield return ["et","Minu netopalk on 3 000 € kuus",null,"igakuine_netosissetulek","3000","provide_data","igakuine_netosissetulek","3000"];
        yield return ["et","Saan iga kuu kätte 3k",null,"igakuine_netosissetulek","3000","provide_data","igakuine_netosissetulek","3000"];
        yield return ["et","Oleme kaks inimest, kes ostavad koos",null,"kaastaotleja","true","provide_data","kaastaotleja","true"];
        yield return ["et","Taotleme laenu kahekesi",null,"kaastaotleja","true","provide_data","kaastaotleja","true"];
        yield return ["et","Mul on 40 tuhat eurot säästetud",null,"omafinantseering","40000","clarify",null,null];
        yield return ["et","Soovin 40 000 € kasutada sissemakseks",null,"omafinantseering","40000","provide_data","omafinantseering","40000"];
        yield return ["et","Kodu hind on umbes 250 tuhat eurot",null,"kinnisvara_ostu_muugi_hind","250000","provide_data","kinnisvara_ostu_muugi_hind","250000"];
        yield return ["et","Kodu hind jääb 250 000 kuni 300 000 € vahele",null,"kinnisvara_ostu_muugi_hind","250000","clarify",null,null];
        yield return ["et","25 aastaks","laenu_tahtaeg_aastates","laenu_tahtaeg_aastates","25","provide_data","laenu_tahtaeg_aastates","25"];
        yield return ["et","Ma pole veel kindel",null,null,null,"clarify",null,null];
        yield return ["et","Palk on 3000 pärast makse",null,"igakuine_netosissetulek","3000","clarify",null,null];
        yield return ["et","Saan umbes 3k kuus",null,"igakuine_netosissetulek","3000","clarify",null,null];
        yield return ["et","Aastane netosissetulek on 50 000 €",null,"igakuine_netosissetulek","50000","clarify",null,null];
        yield return ["et","Teen brutona 3000 eurot kuus",null,"igakuine_netosissetulek","3000","clarify",null,null];
        yield return ["et","Sissetulek on 3k kuni 4k kuus pärast makse",null,"igakuine_netosissetulek","3000","clarify",null,null];
    }

    [Fact]
    public async Task StructuredInstructionsCoverBilingualShorthandAndAmbiguity()
    {
        var model = new FakeModel(ModelResponse("clarify"));
        var controller = new MortgageConversationController(model,null!,null!,
            new MortgageConversationMemory(),NullLogger<MortgageConversationController>.Instance);
        await controller.Turn(new ConversationTurnRequest
        {
            SessionId = Guid.NewGuid(), Language = "en", Message = "Not sure yet"
        },CancellationToken.None);

        var instructions = Assert.Single(model.Instructions);
        Assert.Contains("40 grand",instructions,StringComparison.Ordinal);
        Assert.Contains("saan umbes 3k kuus",instructions,StringComparison.Ordinal);
        Assert.Contains("kaastaotleja=true",instructions,StringComparison.Ordinal);
        Assert.Contains("never choose an endpoint or midpoint",instructions,StringComparison.Ordinal);
        Assert.Contains("what it means for this person's plan",instructions,StringComparison.Ordinal);
        Assert.Contains("exactly ONE purposeful, inviting question",instructions,StringComparison.Ordinal);
        Assert.Contains("explain why you are asking",instructions,StringComparison.Ordinal);
        Assert.Contains("two or three concrete choices",instructions,StringComparison.Ordinal);
        Assert.Contains("about four short sentences maximum",instructions,StringComparison.Ordinal);
    }

    private static string ModelResponse(string intent,
        params (string Field,string Value)[] updates) => JsonSerializer.Serialize(new
    {
        intent,
        reply = "Noted.",
        requiresConfirmation = false,
        pendingField = (string?)null,
        updates = updates.Select(update => new
        {
            field = update.Field,
            value = update.Value,
            operation = "set"
        }).ToArray(),
        termAlternatives = Array.Empty<int>(),
        targetMonthlyPayment = (decimal?)null,
        followUp = (string?)null,
        followUpField = (string?)null,
        suggestedReplies = Array.Empty<string>(),
        nextAction = "none"
    });

    private sealed class FakeModel(params string[] responses) : IMortgageGuidanceModelClient
    {
        public List<string> Contexts { get; } = [];
        public List<string> Instructions { get; } = [];
        public Task<MortgageGuidanceModelResponse> CreateResponseAsync(
            string instructions,IReadOnlyList<MortgageGuidanceInputItem> input,
            IReadOnlyList<MortgageGuidanceToolDefinition> tools,CancellationToken token)
        {
            Instructions.Add(instructions);
            Contexts.Add(input.Single().Content);
            var result = responses[Contexts.Count - 1];
            return Task.FromResult(new MortgageGuidanceModelResponse(null,
                [new MortgageGuidanceToolCall("call", "respond_to_mortgage_turn",result)]));
        }
    }
}
