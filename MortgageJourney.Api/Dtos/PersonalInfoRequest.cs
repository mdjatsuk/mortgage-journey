namespace MortgageJourney.Api.Dtos;

public class PersonalInfoRequest
{
    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public DateOnly? BirthDate { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? MaritalStatus { get; set; }

    public int? Dependants { get; set; }
}