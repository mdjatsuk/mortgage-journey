using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Dtos;

/// <summary>Confirms that a mortgage application was submitted in the prototype.</summary>
public sealed record ApplicationSubmissionConfirmation(
    Guid ApplicationId,
    ApplicationStatus Status,
    DateTimeOffset SubmittedAt,
    string Message)
{
    public MortgageOfferResponse? SelectedOffer { get; init; }
}
