using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

public class EmploymentInfoRequest
{
    public string? EmploymentType { get; set; }

    public decimal? MonthlyNetIncome { get; set; }

    [Range(0, 100000)]
    public decimal? OtherMonthlyIncome { get; set; }
}