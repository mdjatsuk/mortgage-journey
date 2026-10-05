namespace MortgageJourney.Api.Dtos;

public class PropertyInfoRequest
{
    public string? PropertyType { get; set; }

    public string? Location { get; set; }

    public decimal? PropertyPrice { get; set; }

    public decimal? DownPayment { get; set; }
}