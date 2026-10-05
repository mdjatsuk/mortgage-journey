using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

public class PropertyInfoRequest
{
    [Required]
    public string? PropertyType { get; set; }

    [Required]
    public string? Location { get; set; }

    public decimal? PropertyPrice { get; set; }

    public decimal? DownPayment { get; set; }
}