using MortgageJourney.Api.BankAdapters;
using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed class ScenarioSimulationService(
    ApplicationStore store,
    IValidationService validationService,
    IEnumerable<IBankAdapter> bankAdapters) : IScenarioSimulationService
{
    public ScenarioSimulationResult? Simulate(
        Guid applicationId,
        ScenarioSimulationRequest request)
    {
        return store.Execute(applicationId, application =>
        {
            var originalValidation = validationService.Validate(application);
            if (!originalValidation.IsValid)
            {
                var hasMissingFields = originalValidation.Issues.Any(issue =>
                    issue.Code.StartsWith("MISSING_", StringComparison.Ordinal));
                return new ScenarioSimulationResult(
                    null,
                    originalValidation,
                    hasMissingFields ? "APPLICATION_INCOMPLETE" : "VALIDATION_FAILED",
                    hasMissingFields
                        ? "Complete the application before simulating a scenario."
                        : "Application data failed validation.");
            }

            var originalScenario = CreateTemporaryApplication(application);
            var simulatedScenario = CreateTemporaryApplication(application);

            if (request.PropertyPrice is not null)
                simulatedScenario.PropertyInfo.PropertyPrice = request.PropertyPrice;
            if (request.DownPayment is not null)
                simulatedScenario.PropertyInfo.DownPayment = request.DownPayment;

            var validationIssues = validationService
                .Validate(simulatedScenario)
                .Issues
                .ToList();

            if (request.LoanPeriodYears is <= 0 or > 30)
            {
                validationIssues.Add(new ValidationIssue(
                    "INVALID_LOAN_PERIOD",
                    "loanPeriodYears",
                    "Loan period must be between 1 and 30 years."));
            }

            var validation = new ValidationResult(validationIssues.Count == 0, validationIssues);
            if (!validation.IsValid)
            {
                return new ScenarioSimulationResult(
                    null,
                    validation,
                    "INVALID_SIMULATION",
                    "The requested scenario is invalid.");
            }

            var originalPrice = originalScenario.PropertyInfo.PropertyPrice!.Value;
            var originalDownPayment = originalScenario.PropertyInfo.DownPayment!.Value;
            var scenarioPrice = simulatedScenario.PropertyInfo.PropertyPrice!.Value;
            var scenarioDownPayment = simulatedScenario.PropertyInfo.DownPayment!.Value;
            var originalLoanAmount = originalPrice - originalDownPayment;
            var scenarioLoanAmount = scenarioPrice - scenarioDownPayment;
            var originalOffers = bankAdapters
                .Select(adapter => adapter.GenerateOffer(
                    originalScenario,
                    application.LoanPeriodYears))
                .ToDictionary(offer => offer.BankName, StringComparer.Ordinal);
            var scenarioOffers = bankAdapters
                .Select(adapter => adapter.GenerateOffer(
                    simulatedScenario,
                    request.LoanPeriodYears ?? application.LoanPeriodYears))
                .ToDictionary(offer => offer.BankName, StringComparer.Ordinal);

            var comparisons = originalOffers
                .Select(pair =>
                {
                    var scenarioOffer = scenarioOffers[pair.Key];
                    return new BankScenarioComparison(
                        pair.Key,
                        MortgageOfferResponse.From(pair.Value),
                        MortgageOfferResponse.From(scenarioOffer),
                        scenarioOffer.MonthlyPayment - pair.Value.MonthlyPayment,
                        scenarioOffer.TotalRepayment - pair.Value.TotalRepayment,
                        scenarioOffer.TotalInterestCost - pair.Value.TotalInterestCost);
                })
                .ToArray();

            return new ScenarioSimulationResult(
                new ScenarioSimulationResponse(
                    originalLoanAmount,
                    scenarioLoanAmount,
                    scenarioLoanAmount - originalLoanAmount,
                    comparisons),
                validation);
        });
    }

    private static MortgageApplication CreateTemporaryApplication(MortgageApplication source)
    {
        return new MortgageApplication
        {
            Id = source.Id,
            OwnerUserId = source.OwnerUserId,
            Status = source.Status,
            LoanPeriodYears = source.LoanPeriodYears,
            PersonalInfo = new PersonalInfo
            {
                FirstName = source.PersonalInfo.FirstName,
                LastName = source.PersonalInfo.LastName,
                BirthDate = source.PersonalInfo.BirthDate,
                Email = source.PersonalInfo.Email,
                Phone = source.PersonalInfo.Phone,
                MaritalStatus = source.PersonalInfo.MaritalStatus,
                Dependants = source.PersonalInfo.Dependants
            },
            EmploymentInfo = new EmploymentInfo
            {
                EmploymentType = source.EmploymentInfo.EmploymentType,
                MonthlyNetIncome = source.EmploymentInfo.MonthlyNetIncome,
                OtherMonthlyIncome = source.EmploymentInfo.OtherMonthlyIncome
            },
            FinancialInfo = new FinancialInfo
            {
                ExistingLoanPayments = source.FinancialInfo.ExistingLoanPayments,
                CreditCardLimits = source.FinancialInfo.CreditCardLimits
            },
            PropertyInfo = new PropertyInfo
            {
                PropertyType = source.PropertyInfo.PropertyType,
                Location = source.PropertyInfo.Location,
                PropertyPrice = source.PropertyInfo.PropertyPrice,
                DownPayment = source.PropertyInfo.DownPayment
            }
        };
    }
}
