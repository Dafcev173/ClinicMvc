using ClinicMvc.Models;
using ClinicMvc.Repositories;
using ClinicMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicMvc.Controllers;

/// <summary>
/// Dashboard за најавен доктор - прикажува само негови/нејзини податоци.
/// </summary>
[Authorize(Roles = "Doctor")]
public class DoctorDashboardController : Controller
{
    private readonly IDoctorRepository  _doctorRepository;
    private readonly IPatientRepository _patientRepository;
    private readonly IAppointmentService _appointmentService;
    private readonly ICurrentUserService _currentUser;

    public DoctorDashboardController(
        IDoctorRepository doctorRepository,
        IPatientRepository patientRepository,
        IAppointmentService appointmentService,
        ICurrentUserService currentUser)
    {
        _doctorRepository  = doctorRepository;
        _patientRepository = patientRepository;
        _appointmentService = appointmentService;
        _currentUser       = currentUser;
    }

    /// <summary>
    /// GET: /DoctorDashboard
    /// Прикажува: Добредојде порака, денешен распоред, пациенти доделени на докторот.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        // Ако корисникот некако нема поврзан DoctorId (грешка во податоците), одбиј пристап
        if (!_currentUser.DoctorId.HasValue)
            return Forbid();

        var doctorId = _currentUser.DoctorId.Value;

        var doctor = await _doctorRepository.GetByIdAsync(doctorId);
        if (doctor == null) return NotFound();

        var todaySchedule = await _doctorRepository.GetTodayScheduleAsync(doctorId);

        ViewBag.TodaySchedule = todaySchedule;
        return View(doctor);
    }

    /// <summary>
    /// GET: /DoctorDashboard/WorkingHours - Requirement 7/8: докторот си го поставува
    /// работното време и должината на терминските слотови.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> WorkingHours()
    {
        if (!_currentUser.DoctorId.HasValue)
            return Forbid();

        var doctor = await _doctorRepository.GetByIdAsync(_currentUser.DoctorId.Value);
        if (doctor == null) return NotFound();

        return View(doctor);
    }

    /// <summary>POST: /DoctorDashboard/WorkingHours - го зачувува работното време/должината на слот.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> WorkingHours(TimeSpan workStart, TimeSpan workEnd, int slotDurationMinutes)
    {
        if (!_currentUser.DoctorId.HasValue)
            return Forbid();

        var allowedDurations = new[] { 5, 10, 15, 20, 25, 30, 60 };
        if (!allowedDurations.Contains(slotDurationMinutes))
            return BadRequest(new { success = false, errors = new[] { "Должината на терминот мора да биде една од: 5, 10, 15, 20, 25, 30 или 60 минути." } });

        // Стандард за внес на време: 24-часовен формат чч:мм, опсег 00:00 до 24:00 (без AM/PM).
        var oneDay = TimeSpan.FromHours(24);
        if (workStart < TimeSpan.Zero || workStart >= oneDay)
            return BadRequest(new { success = false, errors = new[] { "Почетокот мора да биде во опсег 00:00 - 23:59." } });
        if (workEnd < TimeSpan.Zero || workEnd > oneDay)
            return BadRequest(new { success = false, errors = new[] { "Крајот мора да биде во опсег 00:00 - 24:00." } });

        // Firebird TIME не може да чува "24:00:00" (опсег 00:00:00 - 23:59:59.9999) - "24:00"
        // внесено за крај семантички значи полноќ, па се зачувува како 00:00.
        if (workEnd == oneDay)
            workEnd = TimeSpan.Zero;

        await _doctorRepository.UpdateWorkingHoursAsync(_currentUser.DoctorId.Value, workStart, workEnd, slotDurationMinutes, _currentUser.Username);
        return Ok(new { success = true });
    }

    /// <summary>
    /// POST: /DoctorDashboard/GenerateSlots - Requirement 9: автоматски ги генерира
    /// слободните термини за избраниот период [fromDate, toDate], врз основа на работното
    /// време на докторот.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateSlots(DateTime fromDate, DateTime toDate)
    {
        if (!_currentUser.DoctorId.HasValue)
            return Forbid();

        var (success, generated, errors) = await _appointmentService.GenerateSlotsAsync(_currentUser.DoctorId.Value, fromDate, toDate, _currentUser.Username);
        if (!success)
            return BadRequest(new { success = false, errors });

        return Ok(new { success = true, generated });
    }
}
