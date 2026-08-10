using ClinicMvc.Models;

namespace ClinicMvc.Repositories;

public interface IAppointmentRepository
{
    Task<IEnumerable<Appointment>> SearchAsync(AppointmentFilter filter);
    Task<int> CountAsync(AppointmentFilter filter);
    Task<AppointmentStatistics> GetStatisticsAsync(AppointmentFilter filter);
    Task<Appointment?> GetByIdAsync(int id);

    /// <summary>Креира нов термин директно (со доделен пациент) - Status по default Booked.</summary>
    Task<int> CreateAsync(Appointment appointment, string createdBy);

    /// <summary>Ги менува податоците на постоечки термин (доктор/пациент/датум/време/белешки).</summary>
    Task UpdateAsync(Appointment appointment, string modifiedBy);

    /// <summary>SOFT DELETE - го користи само Administrator (медицинската историја се чува).</summary>
    Task DeleteAsync(int id, string modifiedBy);

    /// <summary>HARD DELETE - трајно го отстранува редот. Го користи Doctor кога брише сопствен слободен слот.</summary>
    Task HardDeleteAsync(int id);

    Task UpdateStatusAsync(int id, string newStatus, string modifiedBy, string? notes = null);

    /// <summary>Го доделува пациент на слободен ('Free') слот и статусот го менува во 'Booked'.</summary>
    Task BookFreeSlotAsync(int id, int patientId, string modifiedBy);

    /// <summary>Го ослободува термин (Patient откажување) - PatientId се враќа на NULL, статус 'Free'.</summary>
    Task ReleaseSlotAsync(int id, string modifiedBy);

    /// <summary>Го бара конкретниот слободен ('Free') слот за доктор/датум/време, ако постои.</summary>
    Task<Appointment?> GetFreeSlotAsync(int doctorId, DateTime date, TimeSpan time);

    /// <summary>Ги враќа времињата на сите слободни ('Free') слотови за доктор на конкретен датум.</summary>
    Task<IEnumerable<TimeSpan>> GetFreeSlotTimesAsync(int doctorId, DateTime date);

    /// <summary>
    /// Сумарен преглед по датум за месечниот календар на пациентскиот портал - за секој датум
    /// враќа колку слотови се слободни и колку вкупно постојат (за да се одреди зелено/црвено).
    /// </summary>
    Task<IEnumerable<DaySlotSummary>> GetMonthSlotSummaryAsync(int? doctorId, string? specialty, DateTime monthStart, DateTime monthEnd);

    /// <summary>
    /// Дали веќе постои активен (не-откажан, не-избришан) термин за дадениот доктор на
    /// точно тој датум/време. excludeId се користи при измена на постоечки термин.
    /// </summary>
    Task<bool> HasConflictAsync(int doctorId, DateTime date, TimeSpan time, int excludeId);

    /// <summary>Ги враќа сите веќе зафатени времиња (Booked/Completed) за доктор на конкретен датум.</summary>
    Task<IEnumerable<TimeSpan>> GetBookedTimesAsync(int doctorId, DateTime date);

    /// <summary>Ги враќа термините на конкретен пациент - идни (Booked) или историски (Completed/Cancelled).</summary>
    Task<IEnumerable<Appointment>> GetPatientAppointmentsAsync(int patientId, bool upcomingOnly);
}
