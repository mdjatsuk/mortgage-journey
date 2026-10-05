using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Dtos;

/// <summary>Compares current application figures with simulated bank offers.</summary>
public sealed record ScenarioSimulationResponse(
    decimal OriginalLoanAmount,
    decimal ScenarioLoanAmount,
    decimal LoanAmountDifference,
    IReadOnlyList<BankScenarioComparison> BankComparisons);

/// <summary>Compares one simulated bank offer with its original offer.</summary>
public sealed record BankScenarioComparison(
    string BankName,
    MortgageOffer OriginalOffer,
    MortgageOffer ScenarioOffer,
    decimal MonthlyPaymentDifference,
    decimal TotalRepaymentDifference,
    decimal TotalInterestCostDifference);
