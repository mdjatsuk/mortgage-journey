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
