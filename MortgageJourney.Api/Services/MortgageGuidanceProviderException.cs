namespace MortgageJourney.Api.Services;

public sealed class MortgageGuidanceProviderException(
    string errorCode,
    string message,
    int httpStatusCode) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;

    public int HttpStatusCode { get; } = httpStatusCode;
}
