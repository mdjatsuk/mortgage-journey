using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;

namespace MortgageJourney.Api.Dtos;

public class EmploymentInfoRequest
{
    [Required]
    public string? EmploymentType { get; set; }

    [Required]
    [Range(0, 100000)]
    public decimal? MonthlyNetIncome { get; set; }

    [Range(0, 100000)]
    public decimal? OtherMonthlyIncome { get; set; }
}