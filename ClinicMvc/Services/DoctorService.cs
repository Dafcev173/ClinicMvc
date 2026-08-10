using ClinicMvc.Models;
using ClinicMvc.Repositories;
using Microsoft.Extensions.Options;

namespace ClinicMvc.Services;

/// <summary>
/// Бизнис логика за доктори - го координира креирањето на доктор
/// заедно со неговата корисничка сметка (два репозиториума во еден чекор),
/// и испраќа е-пошта за потврда (сметката е неактивна додека не се потврди).
/// </summary>
public class DoctorService : IDoctorService
{
    private readonly IDoctorRepository   _doctorRepository;
    private readonly IUserRepository     _userRepository;
    private readonly IPasswordHasher     _passwordHasher;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IEmailConfirmationService _emailConfirmationService;
    private readonly IEmailService       _emailService;
    private readonly EmailSettings       _emailSettings;

    public DoctorService(
        IDoctorRepository doctorRepository,
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IAuditLogRepository auditLogRepository,
        IEmailConfirmationService emailConfirmationService,
        IEmailService emailService,
        IOptions<EmailSettings> emailSettings)
    {
        _doctorRepository   = doctorRepository;
        _userRepository     = userRepository;
        _passwordHasher     = passwordHasher;
        _auditLogRepository = auditLogRepository;
        _emailConfirmationService = emailConfirmationService;
        _emailService       = emailService;
        _emailSettings      = emailSettings.Value;
    }

    public async Task<(bool Success, IEnumerable<string> Errors)> CreateDoctorWithAccountAsync(DoctorCreateViewModel model, string createdBy)
    {
        var errors = new List<string>();

        var existingUser = await _userRepository.GetByUsernameAsync(model.Username);
        if (existingUser != null)
            errors.Add("Ова корисничко ime веќе постои.");

        if (await _userRepository.CountByEmailAsync(model.Email) >= AccountLimits.MaxAccountsPerEmail)
            errors.Add($"Веќе постојат максимум {AccountLimits.MaxAccountsPerEmail} сметки со оваа е-пошта адреса.");

        if (errors.Count > 0)
            return (false, errors);

        var doctor = new Doctor
        {
            FirstName = model.FirstName,
            LastName  = model.LastName,
            Specialty = model.Specialty,
            Phone     = model.Phone,
            IsActive  = model.IsActive
        };
        var doctorId = await _doctorRepository.CreateAsync(doctor, createdBy);

        var passwordHash = _passwordHasher.HashPassword(model.Password);

        var user = new User
        {
            Username       = model.Username,
            PasswordHash   = passwordHash,
            Role           = "Doctor",
            DoctorId       = doctorId,
            Email          = model.Email,
            EmailConfirmed = false,
            CreatedBy      = createdBy
        };
        var userId = await _userRepository.CreateAsync(user);
        user.Id = userId;

        await _auditLogRepository.LogAsync("CREATE", "Doctor", doctorId, createdBy,
            $"Креиран доктор {doctor.FirstName} {doctor.LastName}");
        await _auditLogRepository.LogAsync("CREATE", "User", doctorId, createdBy,
            $"Креирана корисничка сметка '{model.Username}' за доктор {doctor.FirstName} {doctor.LastName}");

        // Испрати е-пошта за потврда - докторот не може да се најави додека не ја потврди.
        await _emailConfirmationService.SendConfirmationEmailAsync(user);

        return (true, errors);
    }

    public async Task<(bool Success, IEnumerable<string> Errors)> UpdateDoctorAsync(Doctor doctor, string modifiedBy)
    {
        await _doctorRepository.UpdateAsync(doctor, modifiedBy);
        await _auditLogRepository.LogAsync("UPDATE", "Doctor", doctor.Id, modifiedBy,
            $"Изменет доктор {doctor.FirstName} {doctor.LastName}");

        return (true, Enumerable.Empty<string>());
    }

    public async Task DeleteDoctorAsync(int id, string modifiedBy)
    {
        await _doctorRepository.DeleteAsync(id, modifiedBy);
        await _auditLogRepository.LogAsync("DELETE", "Doctor", id, modifiedBy, "Soft delete на доктор");

        // Requirement 5/6: при бришење на доктор, ја бришеме и неговата кориснич сметка (со
        // известување по е-пошта пред бришењето) - така веднаш се ослободува местото кон
        // лимитот по е-пошта адреса (Requirement 6), бидејќи USERS.DELETE е трајно бришење.
        var user = await _userRepository.GetByDoctorIdAsync(id);
        if (user != null)
        {
            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                var subject = $"{_emailSettings.ClinicName} - Вашата сметка е избришана";
                var body = $@"
                    <p>Здраво,</p>
                    <p>Ве известуваме дека Вашата докторска сметка ('{Encode(user.Username)}') во
                       {Encode(_emailSettings.ClinicName)} е избришана и повеќе не е активна.</p>
                    <p>Доколку сметате дека ова е грешка или имате прашања, контактирајте нѐ:</p>
                    <p>{Encode(_emailSettings.ClinicContact)}</p>";

                var sent = await _emailService.SendEmailAsync(user.Email, subject, body);
                if (!sent)
                {
                    await _auditLogRepository.LogAsync("UPDATE", "User", user.Id, modifiedBy,
                        $"Известувањето за бришење на сметката НЕ е испратено (SMTP грешка) - {user.Email}");
                }
            }

            await _userRepository.DeleteAsync(user.Id);
            await _auditLogRepository.LogAsync("DELETE", "User", user.Id, modifiedBy,
                $"Избришана корисничка сметка '{user.Username}' (поврзана со избришан доктор)");
        }
    }

    private static string Encode(string value) => System.Net.WebUtility.HtmlEncode(value);
}
