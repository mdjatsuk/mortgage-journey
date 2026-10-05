using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Services;

public interface IKnowledgeService
{
    KnowledgeArticle? GetTopic(string topic);
}
