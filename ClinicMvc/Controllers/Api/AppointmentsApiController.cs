using ClinicMvc.Models;
using ClinicMvc.Models.Api;
using ClinicMvc.Repositories;
using ClinicMvc.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicMvc.Controllers.Api;

/// <summary>
/// JSON API за термини. Ги опфаќа и административниот/докторскиот преглед на сите
/// термини, и пациентската само-услуга (закажување/откажување сопствени термини) -
/// сите преку истиот IAppointmentService што веќе го користат MVC контролерите, за
/// да нема дуплирана бизнис логика меѓу веб-интерфејсот и API-то.
/// </summary>
[ApiController]
[Route("api/appointments")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class AppointmentsApiController : ControllerBase
{
    private readonly IAppointmentRepository _appointmentRepository;
    private readonly IAppointmentService     _appointmentService;
    private readonly ICurrentUserService     _currentUser;

    private const int DefaultPageSize = 10;

    public AppointmentsApiController(
        IAppointmentRepository appointmentRepository,
        IAppointmentService appointmentService,
        ICurrentUserService currentUser)
    {
        _appointmentRepository = appointmentRepository;
        _appointmentService    = appointmentService;
        _currentUser           = currentUser;
    }

    /// <summary>
    /// GET /api/appointments - листа на термини со филтри/странирање. Само Administrator/Doctor.
    /// Doctor корисник автоматски гледа само свои термини (истата рестрикција како во MVC делот).
    /// </summary>
    [HttpGet]
    [Authorize(Roles = "Administrator,Doctor")]
    public async Task<IActionResult> GetAll([FromQuery] AppointmentFilter filter, [FromQuery] int page = 1)
    {
        filter.Page = page < 1 ? 1 : page;

        if (_currentUser.IsDoctor && _currentUser.DoctorId.HasValue)
            filter.RestrictToDoctorId = _currentUser.DoctorId.Value;

        var appointments = await _appointmentRepository.SearchAsync(filter);
        var totalCount    = await _appointmentRepository.CountAsync(filter);

        return Ok(new ApiPagedResult<Appointment>
        {
            Items = appointments,
            Page = filter.Page,
            PageSize = AppointmentFilter.PageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)AppointmentFilter.PageSize)
        });
    }

    /// <summary>
    /// GET /api/appointments/{id} - детали за конкретен термин. Пациент смее да гледа
    /// само сопствен термин; Administrator/Doctor можат да гледаат сите (Doctor само свои).
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null) return NotFound();

        if (_currentUser.IsPatient && appointment.PatientId != _currentUser.PatientId)
            return Forbid();
        if (_currentUser.IsDoctor && appointment.DoctorId != _currentUser.DoctorId)
            return Forbid();

        return Ok(appointment);
    }

    /// <summary>
    /// GET /api/appointments/free-times?doctorId=5&amp;date=2026-08-01 - слободни времиња
    /// (пресметани динамички) за конкретен доктор на конкретен датум.
    /// </summary>
    [HttpGet("free-times")]
    public async Task<IActionResult> GetFreeTimes([FromQuery] int doctorId, [FromQuery] DateTime date)
    {
        var freeTimes = await _appointmentService.GetFreeTimesAsync(doctorId, date);
        return Ok(freeTimes);
    }

    /// <summary>
    /// GET /api/appointments/my?upcoming=true - термините на најавениот пациент
    /// (идни ако upcoming=true, историски ако upcoming=false). Само Patient улога.
    /// </summary>
    [HttpGet("my")]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> GetMyAppointments([FromQuery] bool upcoming = true)
    {
        if (!_currentUser.PatientId.HasValue)
            return BadRequest(new ApiErrorResponse { Errors = new[] { "Вашата сметка нема поврзан пациентски профил." } });

        var appointments = await _appointmentRepository.GetPatientAppointmentsAsync(_currentUser.PatientId.Value, upcoming);
        return Ok(appointments);
    }

    /// <summary>
    /// POST /api/appointments - Administrator/Doctor закажува термин директно (со избран пациент).
    /// </summary>
    [HttpPost]
    [Authorize(Roles = "Administrator,Doctor")]
    public async Task<IActionResult> Create(Appointment model)
    {
        if (_currentUser.IsDoctor && model.DoctorId != _currentUser.DoctorId)
            return Forbid();

        var (success, newId, errors) = await _appointmentService.CreateAppointmentAsync(model, _currentUser.Username);
        if (!success)
            return BadRequest(new ApiErrorResponse { Errors = errors });

        var created = await _appointmentRepository.GetByIdAsync(newId);
        return CreatedAtAction(nameof(GetById), new { id = newId }, created);
    }

    /// <summary>
    /// POST /api/appointments/book - пациентот сам закажува термин на слободно време. Само Patient улога.
    /// </summary>
    [HttpPost("book")]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> Book(ApiBookAppointmentRequest request)
    {
        if (!_currentUser.PatientId.HasValue)
            return BadRequest(new ApiErrorResponse { Errors = new[] { "Вашата сметка нема поврзан пациентски профил." } });

        var (success, errors) = await _appointmentService.BookAppointmentAsync(
            request.DoctorId, request.Date, request.Time, _currentUser.PatientId.Value, _currentUser.Username);

        if (!success)
            return BadRequest(new ApiErrorResponse { Errors = errors });

        return Ok(new { success = true });
    }

    /// <summary>
    /// POST /api/appointments/{id}/cancel - Administrator/Doctor можат да откажат термини
    /// (Doctor само свои); Patient смее да го откаже само сопствениот термин.
    /// </summary>
    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, ApiCancelAppointmentRequest request)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null)
            return NotFound(new ApiErrorResponse { Errors = new[] { "Терминот не постои." } });

        string role;
        if (_currentUser.IsPatient)
        {
            if (appointment.PatientId != _currentUser.PatientId)
                return Forbid();
            role = "Patient";
        }
        else if (_currentUser.IsDoctor)
        {
            if (appointment.DoctorId != _currentUser.DoctorId)
                return Forbid();
            role = "Doctor";
        }
        else
        {
            role = "Administrator";
        }

        var (success, errors) = await _appointmentService.CancelAppointmentAsync(id, _currentUser.Username, role, request.Reason);
        if (!success)
            return BadRequest(new ApiErrorResponse { Errors = errors });

        return Ok(new { success = true });
    }

    /// <summary>POST /api/appointments/{id}/complete - докторот го означува терминот како завршен.</summary>
    [HttpPost("{id:int}/complete")]
    [Authorize(Roles = "Administrator,Doctor")]
    public async Task<IActionResult> Complete(int id, ApiCompleteAppointmentRequest request)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null)
            return NotFound(new ApiErrorResponse { Errors = new[] { "Терминот не постои." } });

        if (_currentUser.IsDoctor && appointment.DoctorId != _currentUser.DoctorId)
            return Forbid();

        var (success, errors) = await _appointmentService.CompleteAppointmentAsync(id, request.Notes, _currentUser.Username);
        if (!success)
            return BadRequest(new ApiErrorResponse { Errors = errors });

        return Ok(new { success = true });
    }
}
