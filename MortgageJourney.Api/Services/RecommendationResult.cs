using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record RecommendationResult(
    MortgageRecommendation? Recommendation,
    string? ErrorCode,
    string? ErrorMessage);
