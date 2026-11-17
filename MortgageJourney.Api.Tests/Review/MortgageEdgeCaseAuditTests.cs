using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MortgageJourney.Api.Tests;

/// <summary>
/// Independent regression probes for the SEB mortgage demo. Test scenarios are
/// synthetic and use real in-process ASP.NET endpoints, not LLM mocks.
/// This file lives on the audit branch; it does not change production behavior.
/// </summary>
public sealed class MortgageEdgeCaseAuditTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    private static Dictionary<string, object> Baseline() => new()
    {
        ["propertyPrice"] = 300000,
        ["downPayment"] = 120000,
        ["loanPeriodYears"] = 30,
        ["monthlyNetIncome"] = 5000,
        ["existingLoanPayments"] = 0,
        ["otherMonthlyIncome"] = 0
    };

    private static async Task<Guid> NewScenario(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/scenarios", Baseline());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    [Theory]
    [InlineData("propertyPrice", -1)]
    [InlineData("propertyPrice", 0)]
    [InlineData("propertyPrice", 10000001)]
    [InlineData("downPayment", -1)]
    [InlineData("downPayment", 300000)]
    [InlineData("downPayment", 310000)]
    [InlineData("loanPeriodYears", 0)]
    [InlineData("loanPeriodYears", 31)]
    [InlineData("monthlyNetIncome", 0)]
    [InlineData("monthlyNetIncome", 100001)]
    [InlineData("existingLoanPayments", -1)]
    [InlineData("existingLoanPayments", 100001)]
    [InlineData("otherMonthlyIncome", -1)]
    [InlineData("otherMonthlyIncome", 100001)]
    public async Task InvalidScenarioInputsAreRejectedWithoutCreatingAnOffer(
        string field, int invalid)
    {
        using var client = factory.CreateClient();
        var data = Baseline();
        data[field] = invalid;
        using var response = await client.PostAsJsonAsync("/api/scenarios", data);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var parsed = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("VALIDATION_FAILED", parsed.RootElement.GetProperty("code").GetString());
        Assert.Contains(parsed.RootElement.GetProperty("issues").EnumerateArray(),
            item => item.GetProperty("field").GetString() == field);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(20)]
    [InlineData(25)]
    [InlineData(30)]
    public async Task WhatIfLoanTermBoundariesDoNotMutateConfirmedThirtyYears(int term)
    {
        using var client = factory.CreateClient();
        var id = await NewScenario(client);
        using var reply = await client.PostAsJsonAsync(
            $"/api/scenarios/{id}/simulate", new { loanPeriodYears = term });
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        using var result = await JsonDocument.ParseAsync(await reply.Content.ReadAsStreamAsync());
        var root = result.RootElement;
        Assert.Equal(30, root.GetProperty("baseline")[0].GetProperty("loanPeriodYears").GetInt32());
        foreach (var offer in root.GetProperty("simulated").EnumerateArray())
        {
            Assert.Equal(term, offer.GetProperty("loanPeriodYears").GetInt32());
            Assert.Equal(180000m, offer.GetProperty("loanAmount").GetDecimal());
            Assert.True(offer.GetProperty("monthlyPayment").GetDecimal() > 0m);
            Assert.True(offer.GetProperty("totalRepayment").GetDecimal() >= 180000m);
        }
        using var read = await client.GetAsync($"/api/scenarios/{id}");
        using var saved = await JsonDocument.ParseAsync(await read.Content.ReadAsStreamAsync());
        Assert.Equal(30, saved.RootElement.GetProperty("loanPeriodYears").GetInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(31)]
    [InlineData(100)]
    public async Task InvalidWhatIfTermsAreRejectedWithoutOverwritingScenario(int term)
    {
        using var client = factory.CreateClient();
        var id = await NewScenario(client);
        using var reply = await client.PostAsJsonAsync(
            $"/api/scenarios/{id}/simulate", new { loanPeriodYears = term });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reply.StatusCode);
        using var saved = await client.GetAsync($"/api/scenarios/{id}");
        using var parsed = await JsonDocument.ParseAsync(await saved.Content.ReadAsStreamAsync());
        Assert.Equal(30, parsed.RootElement.GetProperty("loanPeriodYears").GetInt32());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(100001)]
    public async Task ImpossibleTargetPaymentIsRejected(int amount)
    {
        using var client = factory.CreateClient();
        var id = await NewScenario(client);
        using var reply = await client.PostAsJsonAsync(
            $"/api/scenarios/{id}/simulate", new { targetMonthlyPayment = amount });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reply.StatusCode);
    }

    [Fact]
    public async Task TermComparisonPreservesOriginalAndHasNoDuplicateBackendOfferRecords()
    {
        using var client = factory.CreateClient();
        var id = await NewScenario(client);
        using var response = await client.PostAsJsonAsync(
            $"/api/scenarios/{id}/simulate", new { termAlternatives = new [] { 10, 30, 10 } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var data = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var terms = data.RootElement.GetProperty("alternatives").EnumerateArray()
            .Select(item => item.GetProperty("loanPeriodYears").GetInt32()).ToArray();
        Assert.Equal(new [] { 10, 30 }, terms);
        Assert.Equal(30, data.RootElement.GetProperty("baseline")[0].GetProperty("loanPeriodYears").GetInt32());
        Assert.Equal(30, data.RootElement.GetProperty("simulated")[0].GetProperty("loanPeriodYears").GetInt32());
    }

    [Fact]
    public async Task MoreThanThreeAlternativesAreRejected()
    {
        using var client = factory.CreateClient();
        var id = await NewScenario(client);
        using var response = await client.PostAsJsonAsync(
            $"/api/scenarios/{id}/simulate", new { termAlternatives = new [] { 5, 10, 20, 30 } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task ExtremeDebtBurdenIsExplicitlyMarkedIneligible()
    {
        using var client = factory.CreateClient();
        var data = Baseline();
        data["monthlyNetIncome"] = 700;
        using var create = await client.PostAsJsonAsync("/api/scenarios", data);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var created = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var id = created.RootElement.GetProperty("id").GetGuid();
        using var response = await client.PostAsync($"/api/scenarios/{id}/offers", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var offers = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.All(offers.RootElement.GetProperty("offers").EnumerateArray(),
            offer => Assert.Equal(false, offer.GetProperty("affordability")
                .GetProperty("isWithinThresholds").GetBoolean()));
    }

    [Fact]
    public async Task RepeatedAlternativesNeverPersistToOriginalScenario()
    {
        using var client = factory.CreateClient();
        var id = await NewScenario(client);
        foreach (var term in new [] { 10, 30, 5, 25, 15, 20 })
        {
            using var simulated = await client.PostAsJsonAsync(
                $"/api/scenarios/{id}/simulate",
                new { loanPeriodYears = term, downPayment = 100000 + term * 1000 });
            // The shared Copilot limiter may intentionally stop a rapid burst.
            // Either result is acceptable, but neither may mutate the original.
            Assert.True(simulated.StatusCode is HttpStatusCode.OK or HttpStatusCode.TooManyRequests,
                $"Unexpected status: {simulated.StatusCode}");
            if (simulated.StatusCode == HttpStatusCode.TooManyRequests)
                break;
        }
        using var response = await client.GetAsync($"/api/scenarios/{id}");
        using var persisted = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal(120000m, persisted.RootElement.GetProperty("downPayment").GetDecimal());
        Assert.Equal(30, persisted.RootElement.GetProperty("loanPeriodYears").GetInt32());
        Assert.Equal(5000m, persisted.RootElement.GetProperty("monthlyNetIncome").GetDecimal());
    }
}
