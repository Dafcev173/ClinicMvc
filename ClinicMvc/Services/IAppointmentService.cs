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
    /// HARD DELETE на сопствен слободен ('Free') слот - го користи Doctor. Не смее да се користи
    /// врз термин кој веќе има доделен пациент.
    /// </summary>
    Task<(bool Success, IEnumerable<string> Errors)> DeleteOwnSlotAsync(int id, int doctorId, string username);

    /// <summary>
    /// Пациентот сам закажува термин со избраниот доктор на слободно време - го зазема
    /// постоечкиот 'Free' слот (генериран од докторот). Испраќа е-пошта за потврда при успех.
    /// </summary>
    Task<(bool Success, IEnumerable<string> Errors)> BookAppointmentAsync(int doctorId, DateTime date, TimeSpan time, int patientId, string username);

    /// <summary>
    /// Откажува термин. cancelledByRole е "Patient", "Doctor" или "Administrator" - според тоа
    /// се испраќа известување до другата страна.
    /// </summary>
    Task<(bool Success, IEnumerable<string> Errors)> CancelAppointmentAsync(int id, string username, string cancelledByRole, string? reason = null);

    /// <summary>
    /// Пациентот го откажува СВОЈОТ термин - терминот НЕ се брише, туку се враќа во статус
    /// 'Free' (PatientId = NULL) за да може повторно да се резервира.
    /// </summary>
    Task<(bool Success, IEnumerable<string> Errors)> ReleaseAppointmentAsync(int id, string username);

    /// <summary>Докторот го означува терминот како завршен (Booked -&gt; Completed), со опционални белешки.</summary>
    Task<(bool Success, IEnumerable<string> Errors)> CompleteAppointmentAsync(int id, string? notes, string username);

    /// <summary>Ги враќа слободните времиња (постоечки 'Free' слотови) за доктор на конкретен датум.</summary>
    Task<IEnumerable<TimeSpan>> GetFreeTimesAsync(int doctorId, DateTime date);

    /// <summary>
    /// Requirement 7/8/9: генерира Free слотови за доктор врз основа на неговото работно време,
    /// за секој датум во опсег [fromDate, toDate] (вклучително). Овозможува да се генерираат
    /// слотови однапред за повеќе денови одеднаш (пр. цел месец), а не само ден по ден.
    /// </summary>
    Task<(bool Success, int Generated, IEnumerable<string> Errors)> GenerateSlotsAsync(int doctorId, DateTime fromDate, DateTime toDate, string username);

    /// <summary>Сумарен месечен преглед (зелено/црвено) за календарот на пациентскиот портал.</summary>
    Task<IEnumerable<DaySlotSummary>> GetMonthAvailabilityAsync(int? doctorId, string? specialty, int year, int month);
}
