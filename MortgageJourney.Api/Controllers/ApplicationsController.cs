using Microsoft.AspNetCore.Mvc;
using MortgageJourney.Api.Models;
using MortgageJourney.Api.Services;
using MortgageJourney.Api.Dtos;

namespace MortgageJourney.Api.Controllers;

[ApiController]
[Route("api/applications")]
public class ApplicationsController : ControllerBase
{
    private readonly ApplicationStore _store;

    public ApplicationsController(ApplicationStore store)
    {
        _store = store;
    }

    [HttpPost]
    public ActionResult<MortgageApplication> CreateApplication()
    {
        var application = _store.Create();

        return Ok(application);
    }

    [HttpGet("{id}")]
    public ActionResult<MortgageApplication> GetApplication(Guid id)
    {
        var application = _store.Get(id);

        if (application == null) return NotFound();

        return Ok(application);
    }

    [HttpPut("{id}/personal-info")]
    public ActionResult<MortgageApplication> UpdatePersonalInfo(
        Guid id,
        PersonalInfoRequest request)
    {
        var application = _store.Get(id);

        if (application == null) return NotFound();

        application.PersonalInfo.FirstName = request.FirstName;
        application.PersonalInfo.LastName = request.LastName;
        application.PersonalInfo.BirthDate = request.BirthDate;
        application.PersonalInfo.Email = request.Email;
        application.PersonalInfo.Phone = request.Phone;
        application.PersonalInfo.MaritalStatus = request.MaritalStatus;
        application.PersonalInfo.Dependants = request.Dependants;

        application.CurrentStep = "employment";

        return Ok(application);
    }
}