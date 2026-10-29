namespace MortgageJourney.Api.Dtos;

public class EmploymentInfoRequest
{
    public string? EmploymentType { get; set; }

    public decimal? MonthlyNetIncome { get; set; }

    public decimal? OtherMonthlyIncome { get; set; }
}