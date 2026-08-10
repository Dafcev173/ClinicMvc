using ClinicMvc.Models;
using ClinicMvc.Repositories;
using ClinicMvc.Models.Api;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicMvc.Controllers.Api;

/// <summary>
/// JSON API за пациенти - само Administrator/Doctor смеат да ја гледаат целосната
/// листа на пациенти (исто ограничување како во MVC делот на апликацијата).
/// </summary>
[ApiController]
[Route("api/patients")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Administrator,Doctor")]
public class PatientsApiController : ControllerBase
{
    private readonly IPatientRepository _patientRepository;

    private const int DefaultPageSize = 10;

    public PatientsApiController(IPatientRepository patientRepository)
    {
        _patientRepository = patientRepository;
    }

    /// <summary>GET /api/patients?page=1&amp;pageSize=10&amp;FirstName=...&amp;LastName=...&amp;Embg=...</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] PatientFilter filter, [FromQuery] int page = 1, [FromQuery] int pageSize = DefaultPageSize)
    {
        var validPage = page < 1 ? 1 : page;
        var validPageSize = pageSize is < 1 or > 100 ? DefaultPageSize : pageSize;

        var patients   = await _patientRepository.SearchPagedAsync(filter, validPage, validPageSize);
        var totalCount = await _patientRepository.SearchCountAsync(filter);

        return Ok(new ApiPagedResult<Patient>
        {
            Items = patients,
            Page = validPage,
            PageSize = validPageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)validPageSize)
        });
    }

    /// <summary>GET /api/patients/{id}</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var patient = await _patientRepository.GetByIdAsync(id);
        if (patient == null) return NotFound();
        return Ok(patient);
    }

    /// <summary>GET /api/patients/{id}/history - медицинска историја (странирана).</summary>
    [HttpGet("{id:int}/history")]
    public async Task<IActionResult> GetHistory(int id, [FromQuery] int page = 1, [FromQuery] int pageSize = DefaultPageSize)
    {
        var validPage = page < 1 ? 1 : page;
        var validPageSize = pageSize is < 1 or > 100 ? DefaultPageSize : pageSize;

        var history    = await _patientRepository.GetMedicalHistoryPagedAsync(id, validPage, validPageSize);
        var totalCount = await _patientRepository.GetMedicalHistoryCountAsync(id);

        return Ok(new ApiPagedResult<Appointment>
        {
            Items = history,
            Page = validPage,
            PageSize = validPageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)validPageSize)
        });
    }
}
