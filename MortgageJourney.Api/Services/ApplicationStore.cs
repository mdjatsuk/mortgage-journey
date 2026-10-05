using MortgageJourney.Api.Models;

namespace MortgageJourney.Api.Services;

public class ApplicationStore
{
    private readonly Dictionary<Guid, MortgageApplication> _applications = new();
    private readonly object _syncRoot = new();

    public MortgageApplication Create()
    {
        lock (_syncRoot)
        {
            var application = new MortgageApplication();

            _applications[application.Id] = application;

            return application;
        }
    }

    public MortgageApplication? Get(Guid id)
    {
        lock (_syncRoot)
        {
            return _applications.GetValueOrDefault(id);
        }
    }

    public TResult? Execute<TResult>(Guid id, Func<MortgageApplication, TResult> action)
        where TResult : class
    {
        lock (_syncRoot)
        {
            if (!_applications.TryGetValue(id, out var application))
                return null;

            return action(application);
        }
    }

    public List<MortgageApplication> GetAll()
    {
        lock (_syncRoot)
        {
            return _applications.Values.ToList();
        }
    }

    public bool Delete(Guid id)
    {
        lock (_syncRoot)
        {
            return _applications.Remove(id);
        }
    }
}