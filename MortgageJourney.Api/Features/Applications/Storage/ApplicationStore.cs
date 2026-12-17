using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public class ApplicationStore
{
    private readonly Dictionary<Guid, MortgageApplication> _applications = new();
    private readonly object _syncRoot = new();

    public MortgageApplication Create(string ownerUserId)
    {
        return Create(ownerUserId, _ => { });
    }

    public MortgageApplication Create(
        string ownerUserId,
        Action<MortgageApplication> initialize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);
        ArgumentNullException.ThrowIfNull(initialize);
        lock (_syncRoot)
        {
            var application = new MortgageApplication { OwnerUserId = ownerUserId };
            initialize(application);
            _applications[application.Id] = application;
            return Snapshot(application);
        }
    }

    public MortgageApplication? Get(Guid id)
    {
        lock (_syncRoot)
        {
            return _applications.TryGetValue(id, out var application)
                ? Snapshot(application)
                : null;
        }
    }

    internal TResult? Execute<TResult>(Guid id, Func<MortgageApplication, TResult> action)
        where TResult : class
    {
        lock (_syncRoot)
        {
            if (!_applications.TryGetValue(id, out var application))
                return null;

            return action(application);
        }
    }

    internal static MortgageApplication Snapshot(MortgageApplication application)
    {
        return new MortgageApplication
        {
            Id = application.Id,
            OwnerUserId = application.OwnerUserId,
            Status = application.Status,
            LoanPeriodYears = application.LoanPeriodYears,
            SelectedOfferId = application.SelectedOfferId,
            SubmittedAt = application.SubmittedAt,
            PersonalInfo = new PersonalInfo
            {
                FirstName = application.PersonalInfo.FirstName,
                LastName = application.PersonalInfo.LastName,
                BirthDate = application.PersonalInfo.BirthDate,
                Email = application.PersonalInfo.Email,
                Phone = application.PersonalInfo.Phone,
                MaritalStatus = application.PersonalInfo.MaritalStatus,
                Dependants = application.PersonalInfo.Dependants
            },
            EmploymentInfo = new EmploymentInfo
            {
                EmploymentType = application.EmploymentInfo.EmploymentType,
                MonthlyNetIncome = application.EmploymentInfo.MonthlyNetIncome,
                OtherMonthlyIncome = application.EmploymentInfo.OtherMonthlyIncome
            },
            FinancialInfo = new FinancialInfo
            {
                ExistingLoanPayments = application.FinancialInfo.ExistingLoanPayments,
                CreditCardLimits = application.FinancialInfo.CreditCardLimits
            },
            PropertyInfo = new PropertyInfo
            {
                PropertyType = application.PropertyInfo.PropertyType,
                Location = application.PropertyInfo.Location,
                PropertyPrice = application.PropertyInfo.PropertyPrice,
                DownPayment = application.PropertyInfo.DownPayment
            },
            Offers = application.Offers.Select(Snapshot).ToList(),
            Recommendation = application.Recommendation is null
                ? null
                : Snapshot(application.Recommendation)
        };
    }

    internal static MortgageOffer Snapshot(MortgageOffer offer) =>
        new()
        {
            Id = offer.Id,
            BankName = offer.BankName,
            PropertyPrice = offer.PropertyPrice,
            DownPayment = offer.DownPayment,
            LoanAmount = offer.LoanAmount,
            InterestMargin = offer.InterestMargin,
            ReferenceRate = offer.ReferenceRate,
            TotalInterestRate = offer.TotalInterestRate,
            LoanPeriodYears = offer.LoanPeriodYears,
            MonthlyPayment = offer.MonthlyPayment,
            TotalRepayment = offer.TotalRepayment,
            TotalInterestCost = offer.TotalInterestCost,
            IsEligible = offer.IsEligible,
            Affordability = offer.Affordability,
            Conditions = Array.AsReadOnly(offer.Conditions.ToArray())
        };

    internal static MortgageRecommendation Snapshot(MortgageRecommendation recommendation) =>
        new()
        {
            OfferId = recommendation.OfferId,
            BankName = recommendation.BankName,
            Score = recommendation.Score,
            ReasonCodes = Array.AsReadOnly(recommendation.ReasonCodes.ToArray())
        };
}