using ClinicMvc.Models;
using ClinicMvc.Repositories;
using Microsoft.Extensions.Options;

namespace ClinicMvc.Services;

/// <summary>
/// Слободните времиња за прикажување (на пациентскиот
/// портал и на административниот панел) се пресметуваат динамички според стандардното
/// работно време (SlotSchedule) минус веќе закажаните термини - не постојат посебни
/// "слободни" редови во базата.
/// </summary>
public class AppointmentService : IAppointmentService
{
    private readonly IAppointmentRepository _appointmentRepository;
    private readonly IDoctorRepository      _doctorRepository;
    private readonly IPatientRepository     _patientRepository;
    private readonly IUserRepository        _userRepository;
    private readonly IAuditLogRepository    _auditLogRepository;
    private readonly IEmailService          _emailService;
    private readonly EmailSettings          _emailSettings;

    public AppointmentService(
        IAppointmentRepository appointmentRepository,
        IDoctorRepository doctorRepository,
        IPatientRepository patientRepository,
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        IEmailService emailService,
        IOptions<EmailSettings> emailSettings)
    {
        _appointmentRepository = appointmentRepository;
        _doctorRepository      = doctorRepository;
        _patientRepository     = patientRepository;
        _userRepository        = userRepository;
        _auditLogRepository    = auditLogRepository;
        _emailService          = emailService;
        _emailSettings         = emailSettings.Value;
    }

    public async Task<(bool Success, int NewId, IEnumerable<string> Errors)> CreateAppointmentAsync(Appointment appointment, string username)
    {
        var errors = new List<string>();

        var doctor = await _doctorRepository.GetByIdAsync(appointment.DoctorId);
        if (doctor == null || !doctor.IsActive)
            errors.Add("Избраниот лекар не е активен.");

        if (!appointment.PatientId.HasValue || await _patientRepository.GetByIdAsync(appointment.PatientId.Value) == null)
            errors.Add("Избраниот пациент не постои.");

        if (IsInPast(appointment.AppointmentDate, appointment.AppointmentTime))
            errors.Add("Не може да се закаже термин за минато време.");

        if (!SlotSchedule.IsValidSlotTime(appointment.AppointmentTime))
            errors.Add("Времето мора да биде во работно време (08:00-16:00), на секои 30 минути.");

        if (errors.Count == 0 &&
            await _appointmentRepository.HasConflictAsync(appointment.DoctorId, appointment.AppointmentDate, appointment.AppointmentTime, excludeId: 0))
        {
            errors.Add("Лекарот веќе има закажан термин во ова време.");
        }

        if (errors.Count > 0)
            return (false, 0, errors);

        appointment.Status = AppointmentStatus.Booked;
        var newId = await _appointmentRepository.CreateAsync(appointment, username);
        await _auditLogRepository.LogAsync("CREATE", "Appointment", newId, username,
            $"Закажан термин за {appointment.AppointmentDate:dd.MM.yyyy} {appointment.AppointmentTime}");

        await SendBookingConfirmationAsync(newId, appointment.DoctorId, appointment.PatientId!.Value, appointment.AppointmentDate, appointment.AppointmentTime);

        return (true, newId, Enumerable.Empty<string>());
    }

    public async Task<(bool Success, IEnumerable<string> Errors)> UpdateAppointmentAsync(Appointment appointment, string username)
    {
        var errors = new List<string>();

        var existing = await _appointmentRepository.GetByIdAsync(appointment.Id);
        if (existing == null)
            return (false, new[] { "Терминот не постои." });

        var doctor = await _doctorRepository.GetByIdAsync(appointment.DoctorId);
        if (doctor == null || !doctor.IsActive)
            errors.Add("Избраниот лекар не е активен.");

        if (!appointment.PatientId.HasValue || await _patientRepository.GetByIdAsync(appointment.PatientId.Value) == null)
            errors.Add("Избраниот пациент не постои.");

        if (IsInPast(appointment.AppointmentDate, appointment.AppointmentTime))
            errors.Add("Не може да се закаже термин за минато време.");

        if (!SlotSchedule.IsValidSlotTime(appointment.AppointmentTime))
            errors.Add("Времето мора да биде во работно време (08:00-16:00), на секои 30 минути.");

        if (errors.Count == 0 &&
            await _appointmentRepository.HasConflictAsync(appointment.DoctorId, appointment.AppointmentDate, appointment.AppointmentTime, excludeId: appointment.Id))
        {
            errors.Add("Лекарот веќе има закажан термин во ова време.");
        }

        if (errors.Count > 0)
            return (false, errors);

        await _appointmentRepository.UpdateAsync(appointment, username);
        await _auditLogRepository.LogAsync("UPDATE", "Appointment", appointment.Id, username, "Изменет термин");

        return (true, Enumerable.Empty<string>());
    }

    public async Task DeleteAppointmentAsync(int id, string username)
    {
        await _appointmentRepository.DeleteAsync(id, username);
        await _auditLogRepository.LogAsync("DELETE", "Appointment", id, username, "Soft delete на термин");
    }

    public async Task<(bool Success, IEnumerable<string> Errors)> BookAppointmentAsync(int doctorId, DateTime date, TimeSpan time, int patientId, string username)
    {
        var errors = new List<string>();

        var doctor = await _doctorRepository.GetByIdAsync(doctorId);
        if (doctor == null || !doctor.IsActive)
            errors.Add("Избраниот лекар не е активен.");

        if (IsInPast(date, time))
            errors.Add("Не може да се закаже термин за минато време.");

        if (!SlotSchedule.IsValidSlotTime(time))
            errors.Add("Избраното време не е валидно работно време.");

        if (errors.Count > 0)
            return (false, errors);

        // Проверка на конфликт токму пред создавање - го намалува (но не елиминира целосно
        // под многу висока паралелност) ризикот двајца пациенти да го изберат истиот термин.
        if (await _appointmentRepository.HasConflictAsync(doctorId, date, time, excludeId: 0))
            return (false, new[] { "За жал, некој друг веќе го закажа овој термин. Изберете друго време." });

        var appointment = new Appointment
        {
            DoctorId = doctorId,
            PatientId = patientId,
            AppointmentDate = date.Date,
            AppointmentTime = time,
            Status = AppointmentStatus.Booked
        };

        var newId = await _appointmentRepository.CreateAsync(appointment, username);
        await _auditLogRepository.LogAsync("CREATE", "Appointment", newId, username,
            $"Пациент закажа термин за {date:dd.MM.yyyy} {time}");

        await SendBookingConfirmationAsync(newId, doctorId, patientId, date, time);

        return (true, Enumerable.Empty<string>());
    }

    public async Task<(bool Success, IEnumerable<string> Errors)> CancelAppointmentAsync(int id, string username, string cancelledByRole, string? reason = null)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null)
            return (false, new[] { "Терминот не постои." });

        if (appointment.Status != AppointmentStatus.Booked)
            return (false, new[] { "Може да се откажат само резервирани термини." });

        await _appointmentRepository.UpdateStatusAsync(id, AppointmentStatus.Cancelled, username);
        await _auditLogRepository.LogAsync("UPDATE", "Appointment", id, username,
            $"Термин откажан ({cancelledByRole})" + (string.IsNullOrWhiteSpace(reason) ? "" : $" - {reason}"));

        var doctor  = await _doctorRepository.GetByIdAsync(appointment.DoctorId);
        Patient? patient = appointment.PatientId.HasValue
            ? await _patientRepository.GetByIdAsync(appointment.PatientId.Value)
            : null;

        if (cancelledByRole == "Patient")
        {
            var doctorUser = doctor != null ? await _userRepository.GetByDoctorIdAsync(doctor.Id) : null;
            if (doctorUser != null && !string.IsNullOrWhiteSpace(doctorUser.Email) && patient != null)
            {
                var subject = $"{_emailSettings.ClinicName} - Пациент откажа термин";
                var body = $@"
                    <p>Здраво д-р {Encode(doctor!.FullName)},</p>
                    <p>Пациентот <strong>{Encode(patient.FullName)}</strong> го откажа следниот термин:</p>
                    <ul>
                        <li><strong>Датум:</strong> {appointment.AppointmentDate:dd.MM.yyyy}</li>
                        <li><strong>Време:</strong> {appointment.AppointmentTime:hh\:mm}</li>
                        <li><strong>Време на откажување:</strong> {DateTime.Now:dd.MM.yyyy HH:mm}</li>
                    </ul>";

                var sent = await _emailService.SendEmailAsync(doctorUser.Email, subject, body);
                if (!sent)
                {
                    await _auditLogRepository.LogAsync("UPDATE", "Appointment", id, username,
                        $"Известувањето до докторот НЕ е испратено (SMTP грешка) - {doctorUser.Email}");
                }
            }
            else
            {
                // Не откажуваме тивко - запишуваме зошто известувањето не е испратено,
                // за да не изгледа како да системот „заборавил" да прати е-пошта.
                var why = doctor == null ? "докторот не постои"
                    : doctorUser == null ? "докторот нема поврзана корисничка сметка"
                    : string.IsNullOrWhiteSpace(doctorUser.Email) ? "докторот нема внесено е-пошта"
                    : "пациентот не постои";
                await _auditLogRepository.LogAsync("UPDATE", "Appointment", id, username,
                    $"Известувањето до докторот е прескокнато - {why}.");
            }
        }
        else
        {
            if (patient != null && !string.IsNullOrWhiteSpace(patient.Email) && doctor != null)
            {
                var subject = $"{_emailSettings.ClinicName} - Терминот е откажан";
                var body = $@"
                    <p>Здраво {Encode(patient.FullName)},</p>
                    <p>За жал, вашиот термин со д-р {Encode(doctor.FullName)} закажан за
                       {appointment.AppointmentDate:dd.MM.yyyy} во {appointment.AppointmentTime:hh\:mm} е откажан.</p>
                    {(string.IsNullOrWhiteSpace(reason) ? "" : $"<p><strong>Причина:</strong> {Encode(reason)}</p>")}
                    <p>{Encode(_emailSettings.ClinicContact)}</p>
                    <p>Ве покануваме да закажете нов термин преку вашиот пациентски профил кога ќе ви одговара.</p>";

                var sent = await _emailService.SendEmailAsync(patient.Email, subject, body);
                if (!sent)
                {
                    await _auditLogRepository.LogAsync("UPDATE", "Appointment", id, username,
                        $"Известувањето до пациентот НЕ е испратено (SMTP грешка) - {patient.Email}");
                }
            }
            else
            {
                var why = patient == null ? "пациентот не постои"
                    : string.IsNullOrWhiteSpace(patient.Email) ? "пациентот нема внесено е-пошта"
                    : "докторот не постои";
                await _auditLogRepository.LogAsync("UPDATE", "Appointment", id, username,
                    $"Известувањето до пациентот е прескокнато - {why}.");
            }
        }

        return (true, Enumerable.Empty<string>());
    }

    public async Task<(bool Success, IEnumerable<string> Errors)> CompleteAppointmentAsync(int id, string? notes, string username)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id);
        if (appointment == null)
            return (false, new[] { "Терминот не постои." });

        if (appointment.Status != AppointmentStatus.Booked)
            return (false, new[] { "Може да се завршат само резервирани термини." });

        await _appointmentRepository.UpdateStatusAsync(id, AppointmentStatus.Completed, username, notes);
        await _auditLogRepository.LogAsync("UPDATE", "Appointment", id, username, "Термин означен како завршен");

        return (true, Enumerable.Empty<string>());
    }

    public async Task<IEnumerable<TimeSpan>> GetFreeTimesAsync(int doctorId, DateTime date)
    {
        var bookedTimes = (await _appointmentRepository.GetBookedTimesAsync(doctorId, date)).ToHashSet();
        return SlotSchedule.GetAllSlotTimes()
            .Where(t => !bookedTimes.Contains(t))
            .Where(t => !IsInPast(date, t));
    }

    /// <summary>Дали дадениот датум/време веќе е поминато во однос на моменталното време.</summary>
    private static bool IsInPast(DateTime date, TimeSpan time) => date.Date.Add(time) < DateTime.Now;

    private async Task SendBookingConfirmationAsync(int appointmentId, int doctorId, int patientId, DateTime date, TimeSpan time)
    {
        var patient = await _patientRepository.GetByIdAsync(patientId);
        var doctor  = await _doctorRepository.GetByIdAsync(doctorId);

        if (patient == null || string.IsNullOrWhiteSpace(patient.Email) || doctor == null)
        {
            var why = patient == null ? "пациентот не постои"
                : doctor == null ? "докторот не постои"
                : "пациентот нема внесено е-пошта";
            await _auditLogRepository.LogAsync("UPDATE", "Appointment", appointmentId, "system",
                $"Потврдата за закажување е прескокната - {why}.");
            return;
        }

        var subject = $"{_emailSettings.ClinicName} - Потврда на закажан термин";
        var body = $@"
            <p>Здраво {Encode(patient.FullName)},</p>
            <p>Вашиот термин е успешно закажан:</p>
            <ul>
                <li><strong>Клиника:</strong> {Encode(_emailSettings.ClinicName)}</li>
                <li><strong>Лекар:</strong> {Encode(doctor.FullName)}</li>
                <li><strong>Специјалност:</strong> {Encode(doctor.Specialty ?? "-")}</li>
                <li><strong>Датум:</strong> {date:dd.MM.yyyy}</li>
                <li><strong>Време:</strong> {time:hh\:mm}</li>
                <li><strong>Статус:</strong> Booked</li>
            </ul>
            <p>{_emailSettings.ClinicContact}</p>";

        var sent = await _emailService.SendEmailAsync(patient.Email, subject, body);
        if (!sent)
        {
            await _auditLogRepository.LogAsync("UPDATE", "Appointment", appointmentId, "system",
                $"Потврдата за закажување НЕ е испратена (SMTP грешка) - {patient.Email}");
        }
    }

    private static string Encode(string value) => System.Net.WebUtility.HtmlEncode(value);
}
