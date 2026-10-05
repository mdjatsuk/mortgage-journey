using MortgageJourney.Api.Dtos;
using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public sealed record ApplicationUpdateResult(
    MortgageApplication? Application,
    ValidationResult Validation,
    string? ErrorCode = null,
    string? ErrorMessage = null);
