using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public sealed class StaticKnowledgeService : IKnowledgeService
{
    private static readonly IReadOnlyDictionary<string, KnowledgeArticle> Articles =
        new Dictionary<string, KnowledgeArticle>(StringComparer.OrdinalIgnoreCase)
        {
            ["mortgage"] = new(
                "mortgage",
                "Mortgage",
                "A mortgage is a loan used to finance a property. The property is typically security for the loan."),
            ["down payment"] = new(
                "down payment",
                "Down payment",
                "A down payment is the part of a property's price paid upfront. A larger down payment reduces the amount borrowed."),
            ["interest rate"] = new(
                "interest rate",
                "Interest rate",
                "The interest rate is the cost of borrowing expressed as a percentage. An offer may combine a reference rate and a lender's margin."),
            ["required documents"] = new(
                "required documents",
                "Common mortgage documents",
                "Lenders commonly request proof of identity, income information, details of existing liabilities, and property documents. Exact requirements vary by lender."),
            ["why information is requested"] = new(
                "why information is requested",
                "Why lenders request information",
                "Lenders use applicant, income, liability, and property information to assess affordability, verify details, and evaluate the property used as security.")
        };

    public KnowledgeArticle? GetTopic(string topic)
    {
        var normalizedTopic = topic.Trim();
        if (Articles.TryGetValue(normalizedTopic, out var article))
            return article;

        if (normalizedTopic.Contains("document", StringComparison.OrdinalIgnoreCase))
            return Articles["required documents"];
        if (normalizedTopic.Contains("why", StringComparison.OrdinalIgnoreCase) ||
            normalizedTopic.Contains("request", StringComparison.OrdinalIgnoreCase))
        {
            return Articles["why information is requested"];
        }

        return null;
    }
}
