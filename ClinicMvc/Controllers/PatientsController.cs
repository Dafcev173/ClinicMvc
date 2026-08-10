using ClinicMvc.Models;
using ClinicMvc.Repositories;
using ClinicMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ClinicMvc.Controllers;

/// <summary>
/// Контролер за управување со пациенти.
/// Достапен за Administrator и Doctor - двете улоги можат да гледаат и да додаваат пациенти.
/// Измена и бришење остануваат ограничени само за Administrator.
/// </summary>
[Authorize(Roles = "Administrator,Doctor")]
public class PatientsController : Controller
{
    private readonly IPatientRepository   _patientRepository;
    private readonly IUserRepository      _userRepository;
    private readonly IAuditLogRepository  _auditLogRepository;
    private readonly ICurrentUserService  _currentUser;
    private readonly IEmailService        _emailService;
    private readonly EmailSettings        _emailSettings;

    public PatientsController(
        IPatientRepository patientRepository,
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        ICurrentUserService currentUser,
        IEmailService emailService,
        IOptions<EmailSettings> emailSettings)
    {
        _patientRepository  = patientRepository;
        _userRepository     = userRepository;
        _auditLogRepository = auditLogRepository;
        _currentUser        = currentUser;
        _emailService        = emailService;
        _emailSettings        = emailSettings.Value;
    }

    private const int PageSize = 10;

    /// <summary>GET: /Patients?page=2&amp;FirstName=... - листа со Ime, Презиме, ЕМБГ, Акции, филтрирана и странирана.</summary>
    public async Task<IActionResult> Index(PatientFilter filter, int page = 1)
    {
        var validPage = page < 1 ? 1 : page;

        var patients   = await _patientRepository.SearchPagedAsync(filter, validPage, PageSize);
        var totalCount = await _patientRepository.SearchCountAsync(filter);
        var totalPages = (int)Math.Ceiling(totalCount / (double)PageSize);

        ViewBag.Filter = filter;
        ViewBag.Pagination = new PaginationInfo
        {
            CurrentPage = validPage,
            TotalPages  = totalPages == 0 ? 1 : totalPages,
            TotalCount  = totalCount,
            PageSize    = PageSize
        };

        return View(patients);
    }

    private const int HistoryPageSize = 10;

    /// <summary>GET: /Patients/Details/5?page=2 - детали за пациент и странирана медицинска историја.</summary>
    public async Task<IActionResult> Details(int id, int page = 1)
    {
        var patient = await _patientRepository.GetByIdAsync(id);
        if (patient == null) return NotFound();

        var validPage = page < 1 ? 1 : page;

        var history    = await _patientRepository.GetMedicalHistoryPagedAsync(id, validPage, HistoryPageSize);
        var totalCount = await _patientRepository.GetMedicalHistoryCountAsync(id);
        var totalPages = (int)Math.Ceiling(totalCount / (double)HistoryPageSize);

        ViewBag.MedicalHistory = history;
        ViewBag.Pagination = new PaginationInfo
        {
            CurrentPage = validPage,
            TotalPages  = totalPages == 0 ? 1 : totalPages,
            TotalCount  = totalCount,
            PageSize    = HistoryPageSize
        };

        return View(patient);
    }

    [HttpGet]
    public async Task<IActionResult> GetById(int id)
    {
        var patient = await _patientRepository.GetByIdAsync(id);
        if (patient == null) return NotFound();
        return Json(patient);
    }

    /// <summary>
    /// POST: /Patients/Create
    /// И Administrator и Doctor смеат да додаваат пациенти - докторите често
    /// треба да регистрираат нов пациент во моментот на закажување термин.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Patient patient)
    {
        if (await _patientRepository.EmbgExistsAsync(patient.Embg))
            ModelState.AddModelError("Embg", "ЕМБГ веќе постои во системот.");

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
            return BadRequest(new { success = false, errors });
        }

        var newId = await _patientRepository.CreateAsync(patient, _currentUser.Username);
        await _auditLogRepository.LogAsync("CREATE", "Patient", newId, _currentUser.Username,
            $"Креиран пациент {patient.FirstName} {patient.LastName}");

        return Ok(new { success = true });
    }

    /// <summary>Само Administrator смее да менува пациенти.</summary>
    [Authorize(Roles = "Administrator")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Patient patient)
    {
        if (await _patientRepository.EmbgExistsAsync(patient.Embg, patient.Id))
            ModelState.AddModelError("Embg", "ЕМБГ веќе постои во системот.");

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
            return BadRequest(new { success = false, errors });
        }

        await _patientRepository.UpdateAsync(patient, _currentUser.Username);
        await _auditLogRepository.LogAsync("UPDATE", "Patient", patient.Id, _currentUser.Username,
            $"Изменет пациент {patient.FirstName} {patient.LastName}");

        return Ok(new { success = true });
    }

    /// <summary>Само Administrator смее да брише (soft delete) пациенти.</summary>
    [Authorize(Roles = "Administrator")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        await _patientRepository.DeleteAsync(id, _currentUser.Username);
        await _auditLogRepository.LogAsync("DELETE", "Patient", id, _currentUser.Username, "Soft delete на пациент");

        // Requirement 5/6: ја бришеме и поврзаната кориснич сметка (со известување по
        // е-пошта пред бришењето), за таа веднаш да престане да се смета кон лимитот по е-пошта.
        var user = await _userRepository.GetByPatientIdAsync(id);
        if (user != null)
        {
            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                var subject = $"{_emailSettings.ClinicName} - Вашата сметка е избришана";
                var body = $@"
                    <p>Здраво,</p>
                    <p>Ве известуваме дека Вашата пациентска сметка ('{System.Net.WebUtility.HtmlEncode(user.Username)}') во
                       {System.Net.WebUtility.HtmlEncode(_emailSettings.ClinicName)} е избришана и повеќе не е активна.</p>
                    <p>Доколку сметате дека ова е грешка или имате прашања, контактирајте нѐ:</p>
                    <p>{System.Net.WebUtility.HtmlEncode(_emailSettings.ClinicContact)}</p>";

                var sent = await _emailService.SendEmailAsync(user.Email, subject, body);
                if (!sent)
                {
                    await _auditLogRepository.LogAsync("UPDATE", "User", user.Id, _currentUser.Username,
                        $"Известувањето за бришење на сметката НЕ е испратено (SMTP грешка) - {user.Email}");
                }
            }

            await _userRepository.DeleteAsync(user.Id);
            await _auditLogRepository.LogAsync("DELETE", "User", user.Id, _currentUser.Username,
                $"Избришана корисничка сметка '{user.Username}' (поврзана со избришан пациент)");
        }

        return Ok(new { success = true });
    }
}
