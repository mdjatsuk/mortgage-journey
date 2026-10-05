using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

public class PropertyInfoRequest
{
    [Required]
    public string? PropertyType { get; set; }

    [Required]
    public string? Location { get; set; }

    [Required]
    [Range(1, 10000000)]
    public decimal? PropertyPrice { get; set; }

    [Required]
    [Range(0, 10000000)]
    public decimal? DownPayment { get; set; }
}