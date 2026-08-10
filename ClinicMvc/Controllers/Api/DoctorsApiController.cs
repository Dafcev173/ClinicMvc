using ClinicMvc.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicMvc.Controllers.Api;

/// <summary>
/// Read-only JSON API за доктори - достапно за секоја најавена улога (и пациентите
/// треба да можат да ги видат докторите при закажување термин).
/// </summary>
[ApiController]
[Route("api/doctors")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class DoctorsApiController : ControllerBase
{
    private readonly IDoctorRepository _doctorRepository;

    public DoctorsApiController(IDoctorRepository doctorRepository)
    {
        _doctorRepository = doctorRepository;
    }

    /// <summary>GET /api/doctors - листа на активни доктори.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var doctors = (await _doctorRepository.GetAllAsync()).Where(d => d.IsActive);
        return Ok(doctors);
    }

    /// <summary>GET /api/doctors/{id}</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var doctor = await _doctorRepository.GetByIdAsync(id);
        if (doctor == null) return NotFound();
        return Ok(doctor);
    }

    /// <summary>GET /api/doctors/specialties - листа на сите специјалности (за филтри/dropdown).</summary>
    [HttpGet("specialties")]
    public async Task<IActionResult> GetSpecialties()
    {
        var specialties = await _doctorRepository.GetSpecialtiesAsync();
        return Ok(specialties);
    }
}
