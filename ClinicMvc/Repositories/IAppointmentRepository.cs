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

    Task DeleteAsync(int id, string modifiedBy);

    Task UpdateStatusAsync(int id, string newStatus, string modifiedBy, string? notes = null);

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
