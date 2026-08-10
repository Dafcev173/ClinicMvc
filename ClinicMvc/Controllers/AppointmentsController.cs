using ClinicMvc.Models;
using ClinicMvc.Repositories;
using ClinicMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ClinicMvc.Controllers;

/// <summary>
/// Контролер за управување со термини (Administrator, Doctor).
/// Ги повикува Services слојот за бизнис логика - самиот контролер само ги обликува
/// HTTP одговорите.
///
/// Администраторот/докторот закажува термин директно - избира доктор, пациент,
/// датум и време (слободните времиња се пресметуваат динамички и се прикажуваат
/// во панелот "Слободни термини" десно, како помош при изборот - не се задолжителни).
/// </summary>
[Authorize(Roles = "Administrator,Doctor")]
public class AppointmentsController : Controller
{
    private readonly IAppointmentRepository _appointmentRepository;
    private readonly IDoctorRepository      _doctorRepository;
    private readonly IPatientRepository     _patientRepository;
    private readonly IAppointmentService    _appointmentService;
    private readonly IExportService         _exportService;
    private readonly ICurrentUserService    _currentUser;

    public AppointmentsController(
        IAppointmentRepository appointmentRepository,
        IDoctorRepository      doctorRepository,
        IPatientRepository     patientRepository,
        IAppointmentService    appointmentService,
        IExportService         exportService,
        ICurrentUserService    currentUser)
    {
        _appointmentRepository = appointmentRepository;
        _doctorRepository      = doctorRepository;
        _patientRepository     = patientRepository;
        _appointmentService    = appointmentService;
        _exportService         = exportService;
        _currentUser           = currentUser;
    }

    public async Task<IActionResult> Index()
    {
        var specialties  = await _doctorRepository.GetSpecialtiesAsync();
        var activeDoctors = (await _doctorRepository.GetAllAsync()).Where(d => d.IsActive);

        var vm = new AppointmentIndexViewModel
        {
            Filter      = new AppointmentFilter(),
            Specialties = specialties.Select(s => new SelectListItem(s, s)).ToList(),
            Doctors     = activeDoctors.Select(d => new SelectListItem(d.FullName, d.Id.ToString())).ToList()
        };

        return View(vm);
    }

    // Requirement 4: докторите смеат да ги гледаат/филтрираат ИСКЛУЧИВО сопствените термини -
    // без разлика што праќа клиентот во filter.RestrictToDoctorId, серверски секогаш го
    // присилуваме на _currentUser.DoctorId за логираните доктори (администраторот не е ограничен).
    private void EnforceDoctorScope(AppointmentFilter filter)
    {
        if (_currentUser.IsDoctor && _currentUser.DoctorId.HasValue)
        {
            filter.RestrictToDoctorId = _currentUser.DoctorId.Value;
        }
    }

    [HttpGet]
    public async Task<IActionResult> LoadTable(AppointmentFilter filter)
    {
        EnforceDoctorScope(filter);
        var appointments = await _appointmentRepository.SearchAsync(filter);
        return PartialView("_AppointmentsTable", appointments);
    }

    [HttpGet]
    public async Task<IActionResult> LoadPagination(AppointmentFilter filter)
    {
        EnforceDoctorScope(filter);
        var totalCount = await _appointmentRepository.CountAsync(filter);
        var currentPage = filter.Page < 1 ? 1 : filter.Page;
        var totalPages  = (int)Math.Ceiling(totalCount / (double)AppointmentFilter.PageSize);

        var vm = new PaginationInfo
        {
            CurrentPage = currentPage,
            TotalPages  = totalPages,
            TotalCount  = totalCount,
            PageSize    = AppointmentFilter.PageSize
        };

        return PartialView("_Pagination", vm);
    }

    [HttpGet]
    public async Task<IActionResult> LoadStatistics(AppointmentFilter filter)
    {
        EnforceDoctorScope(filter);
        var stats = await _appointmentRepository.GetStatisticsAsync(filter);
        return PartialView("_Statistics", stats);
    }

    [HttpGet]
    public async Task<IActionResult> GetById(int id)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null) return NotFound();

        // Requirement 4: доктор не смее ниту да ги гледа деталите на туѓ термин.
        if (_currentUser.IsDoctor && appointment.DoctorId != _currentUser.DoctorId)
            return Forbid();

        return Json(appointment);
    }

    [HttpGet]
    public async Task<IActionResult> GetDropdowns()
    {
        var allDoctors = await _doctorRepository.GetAllAsync();
        var activeDoctors = allDoctors.Where(d => d.IsActive);

        if (_currentUser.IsDoctor && _currentUser.DoctorId.HasValue)
        {
            activeDoctors = activeDoctors.Where(d => d.Id == _currentUser.DoctorId.Value);
        }

        var patients = await _patientRepository.GetAllAsync();

        return Json(new
        {
            doctors  = activeDoctors.Select(d => new { d.Id, name = d.FullName }),
            patients = patients.Select(p => new { p.Id, name = p.FullName }),
            statuses = AppointmentStatus.All
        });
    }

    /// <summary>POST: /Appointments/Create - закажува нов термин директно (доктор + пациент избрани рачно).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Appointment model)
    {
        if (_currentUser.IsDoctor && model.DoctorId != _currentUser.DoctorId)
            return Forbid();

        var (success, _, errors) = await _appointmentService.CreateAppointmentAsync(model, _currentUser.Username);
        if (!success)
            return BadRequest(new { success = false, errors });

        return Ok(new { success = true });
    }

    /// <summary>POST: /Appointments/Edit - ги менува податоците на постоечки термин.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Appointment model)
    {
        if (_currentUser.IsDoctor && model.DoctorId != _currentUser.DoctorId)
            return Forbid();

        var (success, errors) = await _appointmentService.UpdateAppointmentAsync(model, _currentUser.Username);
        if (!success)
            return BadRequest(new { success = false, errors });

        return Ok(new { success = true });
    }

    /// <summary>
    /// POST: /Appointments/Delete
    /// Requirement 1/2/4: различно однесување во зависност од улогата -
    ///  - Administrator: soft delete (постоечко однесување, важи за секој термин).
    ///  - Doctor: трајно (hard) бришење, ама само на СОПСТВЕН слободен ('Free') слот -
    ///    резервиран термин на друг доктор или туѓ распоред не смее да се бришат.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (_currentUser.IsDoctor)
        {
            if (!_currentUser.DoctorId.HasValue)
                return Forbid();

            var (success, errors) = await _appointmentService.DeleteOwnSlotAsync(id, _currentUser.DoctorId.Value, _currentUser.Username);
            if (!success)
                return BadRequest(new { success = false, errors });

            return Ok(new { success = true });
        }

        if (!_currentUser.IsAdministrator)
            return Forbid();

        await _appointmentService.DeleteAppointmentAsync(id, _currentUser.Username);
        return Ok(new { success = true });
    }

    /// <summary>
    /// POST: /Appointments/Cancel - Administrator може да откаже секој термин;
    /// Doctor само свои. Ако терминот бил резервиран, пациентот се известува по е-пошта.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null)
            return NotFound(new { success = false, errors = new[] { "Терминот не постои." } });

        if (_currentUser.IsDoctor && appointment.DoctorId != _currentUser.DoctorId)
            return Forbid();

        var role = _currentUser.IsDoctor ? "Doctor" : "Administrator";
        var (success, errors) = await _appointmentService.CancelAppointmentAsync(id, _currentUser.Username, role, reason);
        if (!success)
            return BadRequest(new { success = false, errors });

        return Ok(new { success = true });
    }

    /// <summary>POST: /Appointments/Complete - докторот го означува резервиран термин како завршен.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(int id, string? notes)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null)
            return NotFound(new { success = false, errors = new[] { "Терминот не постои." } });

        if (_currentUser.IsDoctor && appointment.DoctorId != _currentUser.DoctorId)
            return Forbid();

        var (success, errors) = await _appointmentService.CompleteAppointmentAsync(id, notes, _currentUser.Username);
        if (!success)
            return BadRequest(new { success = false, errors });

        return Ok(new { success = true });
    }

    /// <summary>
    /// GET: /Appointments/ExportExcel
    /// Ги извезува термините кои одговараат на тековните филтри во Excel датотека.
    /// Не се применува пагинација - извозот ги содржи сите филтрирани записи.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ExportExcel(AppointmentFilter filter)
    {
        EnforceDoctorScope(filter);
        filter.Page = 1;

        var appointments = await GetAllFilteredAsync(filter);
        var fileBytes = _exportService.ExportAppointmentsToExcel(appointments);

        return File(fileBytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"termini_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
    }

    /// <summary>GET: /Appointments/ExportPdf - извоз на филтрираните термини во PDF.</summary>
    [HttpGet]
    public async Task<IActionResult> ExportPdf(AppointmentFilter filter)
    {
        EnforceDoctorScope(filter);
        filter.Page = 1;

        var appointments = await GetAllFilteredAsync(filter);
        var fileBytes = _exportService.ExportAppointmentsToPdf(appointments);

        return File(fileBytes, "application/pdf", $"termini_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
    }

    /// <summary>
    /// Ги вчитува СИТЕ записи (без пагинација) кои одговараат на филтрите - за извоз.
    /// Го користи истиот SearchAsync, но со голем PageSize за да ги земе сите одеднаш.
    /// </summary>
    private async Task<IEnumerable<Appointment>> GetAllFilteredAsync(AppointmentFilter filter)
    {
        var totalCount = await _appointmentRepository.CountAsync(filter);
        var exportFilter = new AppointmentFilter
        {
            PatientFirstName   = filter.PatientFirstName,
            PatientLastName    = filter.PatientLastName,
            PatientEmbg        = filter.PatientEmbg,
            DoctorName         = filter.DoctorName,
            Specialty          = filter.Specialty,
            Date               = filter.Date,
            SortBy             = filter.SortBy,
            SortDirection      = filter.SortDirection,
            RestrictToDoctorId = filter.RestrictToDoctorId,
            Page               = 1
        };

        // SearchAsync секогаш странира според AppointmentFilter.PageSize (10) - за извоз
        // го читаме сето со повторни повици наместо да менуваме постојана константа.
        var all = new List<Appointment>();
        var pages = (int)Math.Ceiling(totalCount / (double)AppointmentFilter.PageSize);
        for (var page = 1; page <= Math.Max(pages, 1); page++)
        {
            exportFilter.Page = page;
            var pageItems = await _appointmentRepository.SearchAsync(exportFilter);
            all.AddRange(pageItems);
        }

        return all;
    }
}
