using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MortgageJourney.Api.Tests;

public sealed class GuestScenarioSimulationApiTests(DevelopmentApiFactory factory)
    : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task WhatIf_CalculatesAlternativeWithoutMutatingOriginalScenario()
    {
        using var client = factory.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/scenarios", new
        {
            propertyPrice = 200000,
            downPayment = 40000,
            loanPeriodYears = 25,
            monthlyNetIncome = 3200,
            existingLoanPayments = 0,
            otherMonthlyIncome = 0
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var original = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
        var id = original.RootElement.GetProperty("id").GetGuid();

        using var simulation = await client.PostAsJsonAsync(
            "/api/scenarios/" + id + "/simulate",
            new { downPayment = 50000, loanPeriodYears = 30 });
        Assert.True(simulation.StatusCode == HttpStatusCode.OK,
            await simulation.Content.ReadAsStringAsync());
        using var response = await JsonDocument.ParseAsync(await simulation.Content.ReadAsStreamAsync());
        var body = response.RootElement;
        Assert.True(body.GetProperty("isIndicativeSimulation").GetBoolean());
        var before = body.GetProperty("baseline").EnumerateArray().ToArray();
        var after = body.GetProperty("simulated").EnumerateArray().ToArray();
        Assert.Equal(3, before.Length);
        Assert.Equal(3, after.Length);
        Assert.Equal(25, before[0].GetProperty("loanPeriodYears").GetInt32());
        Assert.Equal(30, after[0].GetProperty("loanPeriodYears").GetInt32());
        Assert.True(before[0].GetProperty("loanAmount").GetDecimal()
            > after[0].GetProperty("loanAmount").GetDecimal());

        using var stored = await client.GetAsync("/api/scenarios/" + id);
        using var persisted = await JsonDocument.ParseAsync(await stored.Content.ReadAsStreamAsync());
        Assert.Equal(40000m, persisted.RootElement.GetProperty("downPayment").GetDecimal());
        Assert.Equal(25, persisted.RootElement.GetProperty("loanPeriodYears").GetInt32());
    }

    [Fact]
    public async Task WhatIf_ComparesIncomeAndTermsWithoutUpdatingStoredValues()
    {
        using var client = factory.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/scenarios", new
        {
            propertyPrice = 200000, downPayment = 40000,
            loanPeriodYears = 25, monthlyNetIncome = 3200,
            existingLoanPayments = 0, otherMonthlyIncome = 0
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdData = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
        var id = createdData.RootElement.GetProperty("id").GetGuid();

        using var simulated = await client.PostAsJsonAsync(
            "/api/scenarios/" + id + "/simulate",
            new { monthlyNetIncome = 4500, existingLoanPayments = 200,
                  termAlternatives = new [] {25, 30} });
        Assert.Equal(HttpStatusCode.OK, simulated.StatusCode);
        using var data = await JsonDocument.ParseAsync(await simulated.Content.ReadAsStreamAsync());
        var root = data.RootElement;
        var alternatives = root.GetProperty("alternatives").EnumerateArray().ToArray();
        Assert.Equal(2, alternatives.Length);
        Assert.Equal(25, alternatives[0].GetProperty("loanPeriodYears").GetInt32());
        Assert.Equal(30, alternatives[1].GetProperty("loanPeriodYears").GetInt32());
        Assert.Equal(4500m, root.GetProperty("inputs").GetProperty("monthlyNetIncome").GetDecimal());
        Assert.Equal(200m, root.GetProperty("inputs").GetProperty("existingLoanPayments").GetDecimal());

        using var stored = await client.GetAsync("/api/scenarios/" + id);
        using var snapshot = await JsonDocument.ParseAsync(await stored.Content.ReadAsStreamAsync());
        Assert.Equal(3200m, snapshot.RootElement.GetProperty("monthlyNetIncome").GetDecimal());
        Assert.Equal(0m, snapshot.RootElement.GetProperty("existingLoanPayments").GetDecimal());
    }

    [Fact]
    public async Task WhatIf_TargetMonthlyPaymentIsComputedByBackendNotByModel()
    {
        using var client = factory.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/scenarios", new
        {
            propertyPrice = 200000, downPayment = 40000,
            loanPeriodYears = 25, monthlyNetIncome = 3600,
            existingLoanPayments = 0, otherMonthlyIncome = 0
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdData = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
        var id = createdData.RootElement.GetProperty("id").GetGuid();

        using var simulated = await client.PostAsJsonAsync(
            "/api/scenarios/" + id + "/simulate", new { targetMonthlyPayment = 750 });
        Assert.Equal(HttpStatusCode.OK, simulated.StatusCode);
        using var response = await JsonDocument.ParseAsync(await simulated.Content.ReadAsStreamAsync());
        var body = response.RootElement;
        var suggestion = body.GetProperty("suggestedDownPayment");
        Assert.Equal(JsonValueKind.Number, suggestion.ValueKind);
        Assert.True(suggestion.GetDecimal() > 40000m);
        Assert.Contains(body.GetProperty("simulated").EnumerateArray(), offer =>
            offer.GetProperty("monthlyPayment").GetDecimal() <= 750m &&
            offer.GetProperty("affordability").GetProperty("isWithinThresholds").GetBoolean());
    }

    [Fact]
    public async Task BankBExposesRealModeledReasonForCheaperButIneligibleOffer()
    {
        using var client = factory.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/scenarios",new {
            propertyPrice=220000, downPayment=33000,
            loanPeriodYears=30, monthlyNetIncome=3000,
            existingLoanPayments=0, otherMonthlyIncome=0
        });
        Assert.Equal(HttpStatusCode.Created,created.StatusCode);
        using var record = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
        var id=record.RootElement.GetProperty("id").GetGuid();
        using var response=await client.PostAsync("/api/scenarios/"+id+"/offers",null);
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        using var body=await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var offers=body.RootElement.GetProperty("offers").EnumerateArray().ToArray();
        var bankB=offers.Single(o=>o.GetProperty("bankName").GetString()=="Bank B (Simulated)");
        Assert.False(bankB.GetProperty("isEligible").GetBoolean());
        Assert.Contains(bankB.GetProperty("conditions").EnumerateArray(),condition=>
            condition.GetString()!.Contains("20 %"));
        Assert.Equal(85m,bankB.GetProperty("affordability").GetProperty("estimatedLtvPercentage").GetDecimal());
    }

    [Fact]
    public async Task Affordability_ExposesBackendDstiLimitAndIneligibleOffers()
    {
        using var client = factory.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/scenarios", new
        {
            propertyPrice = 500000,
            downPayment = 75000,
            loanPeriodYears = 25,
            monthlyNetIncome = 1200,
            existingLoanPayments = 300,
            otherMonthlyIncome = 0
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
        var id = createdJson.RootElement.GetProperty("id").GetGuid();
        using var offers = await client.PostAsync("/api/scenarios/" + id + "/offers", null);
        Assert.Equal(HttpStatusCode.OK, offers.StatusCode);
        using var response = await JsonDocument.ParseAsync(await offers.Content.ReadAsStreamAsync());
        var all = response.RootElement.GetProperty("offers").EnumerateArray().ToArray();
        Assert.Equal(3, all.Length);
        Assert.All(all, offer =>
        {
            var assessment = offer.GetProperty("affordability");
            Assert.Equal(50m, assessment.GetProperty("dstiLimitPercentage").GetDecimal());
            Assert.False(assessment.GetProperty("isWithinThresholds").GetBoolean());
            Assert.True(assessment.GetProperty("dstiPercentage").GetDecimal() > 50m);
        });
    }
}
