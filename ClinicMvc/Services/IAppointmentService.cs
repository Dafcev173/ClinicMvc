using ClinicMvc.Models;

namespace ClinicMvc.Services;

/// <summary>
/// Бизнис логика за термини - валидации, координација со Doctor/Patient
/// репозиториумите, и известувања по е-пошта.
/// </summary>
public interface IAppointmentService
{
    /// <summary>
    /// Креира нов термин директно (Administrator/Doctor - со избор на пациент од листа).
    /// Праќа е-пошта за потврда до пациентот.
    /// </summary>
    Task<(bool Success, int NewId, IEnumerable<string> Errors)> CreateAppointmentAsync(Appointment appointment, string username);

    /// <summary>Ги менува податоците на постоечки термин (Administrator/Doctor).</summary>
    Task<(bool Success, IEnumerable<string> Errors)> UpdateAppointmentAsync(Appointment appointment, string username);

    /// <summary>Soft delete на термин - само Administrator.</summary>
    Task DeleteAppointmentAsync(int id, string username);

    /// <summary>
    /// Пациентот сам закажува термин со избраниот доктор на слободно време (пресметано
    /// динамички). Го проверува конфликтот и испраќа е-пошта за потврда при успех.
    /// </summary>
    Task<(bool Success, IEnumerable<string> Errors)> BookAppointmentAsync(int doctorId, DateTime date, TimeSpan time, int patientId, string username);

    /// <summary>
    /// Откажува термин. cancelledByRole е "Patient", "Doctor" или "Administrator" - според тоа
    /// се испраќа известување до другата страна.
    /// </summary>
    Task<(bool Success, IEnumerable<string> Errors)> CancelAppointmentAsync(int id, string username, string cancelledByRole, string? reason = null);

    /// <summary>Докторот го означува терминот како завршен (Booked -&gt; Completed), со опционални белешки.</summary>
    Task<(bool Success, IEnumerable<string> Errors)> CompleteAppointmentAsync(int id, string? notes, string username);

    /// <summary>Ги враќа слободните времиња (динамички пресметани) за доктор на конкретен датум.</summary>
    Task<IEnumerable<TimeSpan>> GetFreeTimesAsync(int doctorId, DateTime date);
}
