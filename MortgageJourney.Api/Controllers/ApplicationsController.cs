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

    [HttpPut("{id}/employment")]
    public ActionResult<MortgageApplication> UpdateEmploymentInfo(
        Guid id,
        EmploymentInfoRequest request)
    {
        var application = _store.Get(id);

        if (application == null) return NotFound();

        application.EmploymentInfo.EmploymentType = request.EmploymentType;
        application.EmploymentInfo.MonthlyNetIncome = request.MonthlyNetIncome;
        application.EmploymentInfo.OtherMonthlyIncome = request.OtherMonthlyIncome;

        application.CurrentStep = "financial-info";

        return Ok(application);
    }

    [HttpPut("{id}/financial-info")]
    public ActionResult<MortgageApplication> UpdateFinancialInfo(
        Guid id,
        FinancialInfoRequest request)
    {
        var application = _store.Get(id);

        if (application == null) return NotFound();

        application.FinancialInfo.ExistingLoanPayments =
            request.ExistingLoanPayments;

        application.FinancialInfo.CreditCardLimits =
            request.CreditCardLimits;

        application.CurrentStep = "property";

        return Ok(application);
    }

    [HttpPut("{id}/property")]
    public ActionResult<MortgageApplication> UpdatePropertyInfo(
        Guid id,
        PropertyInfoRequest request)
    {
        var application = _store.Get(id);

        if (application == null) return NotFound();

        if (request.DownPayment > request.PropertyPrice)
        {
            return BadRequest("Down payment cannot be greater than property price.");
        }

        application.PropertyInfo.PropertyType = request.PropertyType;
        application.PropertyInfo.Location = request.Location;
        application.PropertyInfo.PropertyPrice = request.PropertyPrice;
        application.PropertyInfo.DownPayment = request.DownPayment;

        application.CurrentStep = "offers";

        return Ok(application);
    }
}