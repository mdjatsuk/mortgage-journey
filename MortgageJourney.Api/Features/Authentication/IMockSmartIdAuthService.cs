namespace MortgageJourney.Api.Auth;

public interface IMockSmartIdAuthService
{
    MockSmartIdChallengeResponse? Start(string userId);

    MockSmartIdTokenResponse? Confirm(Guid challengeId);
}
