using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public class ApplicationStore
{
    private readonly Dictionary<Guid, MortgageApplication> _applications = new();

    public MortgageApplication Create()
    {
        var application = new MortgageApplication();

        _applications[application.Id] = application;

        return application;
    }

    public MortgageApplication? Get(Guid id)
    {
        return _applications.GetValueOrDefault(id);
    }

    public List<MortgageApplication> GetAll()
    {
        return _applications.Values.ToList();
    }

    public bool Delete(Guid id)
    {
        return _applications.Remove(id);
    }
}