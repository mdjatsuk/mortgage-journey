using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Services;

namespace MortgageJourney.Api.Controllers;

public sealed record TermExplorationRequest(
    [property: Range(15000, 10000000)] decimal PropertyPrice,
    [property: Range(0, 10000000)] decimal DownPayment,
    [property: MinLength(2)] int[] Terms);

public sealed record TermExplorationOption(
    int Years, decimal MonthlyPayment, decimal TotalInterest, decimal TotalRepayment);

public sealed record TermExplorationResponse(
    decimal Principal, decimal AssumedAnnualRate, IReadOnlyList<TermExplorationOption> Options,
    string Disclosure);

/// <summary>
/// Educational comparison available before creating a bank offer or finalizing
/// application details. Uses an explicit hypothetical fixed rate, never claims
/// eligibility, or returns any real bank quote.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/mortgage-education")]
public sealed class MortgageEducationController(IMortgageCalculationService calculations)
    : ControllerBase
{
    private const decimal IllustrativeRate = 4.5m;

    [HttpPost("term-comparison")]
    public ActionResult<TermExplorationResponse> CompareTerms([FromBody] TermExplorationRequest request)
    {
        if (request.PropertyPrice is < 15000m or > 10000000m ||
            request.DownPayment < 0 || request.DownPayment >= request.PropertyPrice ||
            request.Terms is null || request.Terms.Length is < 2 or > 3 ||
            request.Terms.Distinct().Count() != request.Terms.Length ||
            request.Terms.Any(t => t is < 1 or > 30))
            return BadRequest(new { code = "INVALID_EDUCATIONAL_COMPARISON" });

        var values = request.Terms.Select(term =>
        {
            var calculated = calculations.Calculate(
                request.PropertyPrice, request.DownPayment, IllustrativeRate, term);
            return new TermExplorationOption(term, calculated.MonthlyPayment,
                calculated.TotalInterestCost, calculated.TotalRepayment);
        }).ToArray();

        return Ok(new TermExplorationResponse(
            request.PropertyPrice - request.DownPayment, IllustrativeRate, values,
            "Illustrative fixed 4.5% rate for educational comparison only. Not a real Euribor rate, loan offer or affordability decision. Fees and future changes excluded."));
    }
}
