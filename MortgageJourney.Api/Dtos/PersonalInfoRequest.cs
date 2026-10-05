using System.ComponentModel.DataAnnotations;

namespace MortgageJourney.Api.Dtos;

public class PersonalInfoRequest
{
    [Required]
    public string? FirstName { get; set; }

    [Required]
    public string? LastName { get; set; }

    [Required]
    public DateOnly? BirthDate { get; set; }

    [Required]
    [EmailAddress]
    public string? Email { get; set; }

    [Required]
    public string? Phone { get; set; }

    [Required]
    public string? MaritalStatus { get; set; }

    [Range(0, 20)]
    public int? Dependants { get; set; }
}