using System.Text;
using ClinicMvc.Data;
using ClinicMvc.Models;
using Dapper;

namespace ClinicMvc.Repositories;

/// <summary>
/// Репозиториум за термини. Поддржува Soft Delete, audit колони и рестрикција по
/// доктор (за докторска улога која смее да гледа само свои термини).
///
/// НАПОМЕНА: колоната во базата се вика PARIENTID (историски typo), но полето во
/// C# моделот е PatientId - алијасирано преку "AS" во сите SELECT изрази подолу.
/// </summary>
public class AppointmentRepository : IAppointmentRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    private const string FromJoinSql = @"
        FROM APPOINTMENTS a
        JOIN      DOCTORS  d ON d.ID = a.DOCTORID
        LEFT JOIN PATIENTS p ON p.ID = a.PARIENTID";

    private const string SelectColumns = @"
        a.ID, a.DOCTORID, a.PARIENTID AS PATIENTID,
        a.APPOINTMENTDATE, a.APPOINTMENTTIME, a.STATUS, a.NOTES,
        (d.FIRSTNAME || ' ' || d.LASTNAME) AS DOCTORNAME,
        (p.FIRSTNAME || ' ' || p.LASTNAME) AS PATIENTNAME,
        p.EMAIL AS PATIENTEMAIL,
        d.SPECIALTY AS DOCTORSPECIALTY";

    public AppointmentRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    private static (string WhereClause, DynamicParameters Parameters) BuildWhereClause(AppointmentFilter filter)
    {
        var sb = new StringBuilder("WHERE a.ISDELETED = FALSE AND a.STATUS <> 'Free'");
        var p  = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(filter.PatientFirstName))
        {
            sb.Append(" AND UPPER(p.FIRSTNAME) LIKE UPPER(@PatientFirstName)");
            p.Add("PatientFirstName", $"%{filter.PatientFirstName.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(filter.PatientLastName))
        {
            sb.Append(" AND UPPER(p.LASTNAME) LIKE UPPER(@PatientLastName)");
            p.Add("PatientLastName", $"%{filter.PatientLastName.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(filter.PatientEmbg))
        {
            sb.Append(" AND p.EMBG LIKE @PatientEmbg");
            p.Add("PatientEmbg", $"%{filter.PatientEmbg.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(filter.DoctorName))
        {
            sb.Append(" AND UPPER(d.FIRSTNAME || ' ' || d.LASTNAME) LIKE UPPER(@DoctorName)");
            p.Add("DoctorName", $"%{filter.DoctorName.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(filter.Specialty))
        {
            sb.Append(" AND d.SPECIALTY = @Specialty");
            p.Add("Specialty", filter.Specialty);
        }
        if (filter.Date.HasValue)
        {
            sb.Append(" AND a.APPOINTMENTDATE = @Date");
            p.Add("Date", filter.Date.Value.Date);
        }

        // Безбедносна рестрикција - доктор-корисник смее да гледа само свои термини.
        if (filter.RestrictToDoctorId.HasValue)
        {
            sb.Append(" AND a.DOCTORID = @RestrictToDoctorId");
            p.Add("RestrictToDoctorId", filter.RestrictToDoctorId.Value);
        }

        return (sb.ToString(), p);
    }

    private static string GetOrderByColumn(string? sortBy) => sortBy?.ToLowerInvariant() switch
    {
        "time"    => "a.APPOINTMENTTIME",
        "patient" => "p.LASTNAME, p.FIRSTNAME",
        "doctor"  => "d.LASTNAME, d.FIRSTNAME",
        "status"  => "a.STATUS",
        _         => "a.APPOINTMENTDATE"
    };

    public async Task<IEnumerable<Appointment>> SearchAsync(AppointmentFilter filter)
    {
        using var connection = _connectionFactory.CreateConnection();
        var (where, p) = BuildWhereClause(filter);

        var orderColumn = GetOrderByColumn(filter.SortBy);
        var direction = string.Equals(filter.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "DESC" : "ASC";

        var page = filter.Page < 1 ? 1 : filter.Page;
        var skip = (page - 1) * AppointmentFilter.PageSize;
        p.Add("PageSize", AppointmentFilter.PageSize);
        p.Add("Skip", skip);

        var sql = $@"
            SELECT FIRST @PageSize SKIP @Skip
                {SelectColumns}
            {FromJoinSql}
            {where}
            ORDER BY {orderColumn} {direction}";

        return await connection.QueryAsync<Appointment>(sql, p);
    }

    public async Task<int> CountAsync(AppointmentFilter filter)
    {
        using var connection = _connectionFactory.CreateConnection();
        var (where, p) = BuildWhereClause(filter);
        var sql = $@"SELECT COUNT(*) {FromJoinSql} {where}";
        return await connection.ExecuteScalarAsync<int>(sql, p);
    }

    public async Task<AppointmentStatistics> GetStatisticsAsync(AppointmentFilter filter)
    {
        using var connection = _connectionFactory.CreateConnection();
        var (where, p) = BuildWhereClause(filter);

        var sql = $@"
            SELECT
                COUNT(*) AS TOTAL,
                COALESCE(SUM(CASE WHEN a.STATUS = 'Booked'    THEN 1 ELSE 0 END), 0) AS BOOKED,
                COALESCE(SUM(CASE WHEN a.STATUS = 'Completed' THEN 1 ELSE 0 END), 0) AS COMPLETED,
                COALESCE(SUM(CASE WHEN a.STATUS = 'Cancelled' THEN 1 ELSE 0 END), 0) AS CANCELLED
            {FromJoinSql}
            {where}";

        var stats = await connection.QueryFirstOrDefaultAsync<AppointmentStatistics>(sql, p);
        return stats ?? new AppointmentStatistics();
    }

    public async Task<Appointment?> GetByIdAsync(int id)
    {
        using var connection = _connectionFactory.CreateConnection();
        var sql = $@"SELECT {SelectColumns} {FromJoinSql} WHERE a.ID = @Id";
        return await connection.QueryFirstOrDefaultAsync<Appointment>(sql, new { Id = id });
    }

    public async Task<int> CreateAsync(Appointment appointment, string createdBy)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"INSERT INTO APPOINTMENTS
                                (DOCTORID, PARIENTID, APPOINTMENTDATE, APPOINTMENTTIME, STATUS, NOTES,
                                 ISDELETED, CREATEDON, CREATEDBY)
                              VALUES
                                (@DoctorId, @PatientId, @AppointmentDate, @AppointmentTime, @Status, @Notes,
                                 FALSE, CURRENT_TIMESTAMP, @CreatedBy)
                              RETURNING ID";
        return await connection.ExecuteScalarAsync<int>(sql, new
        {
            appointment.DoctorId,
            appointment.PatientId,
            AppointmentDate = appointment.AppointmentDate.Date,
            appointment.AppointmentTime,
            appointment.Status,
            appointment.Notes,
            CreatedBy = createdBy
        });
    }

    public async Task UpdateAsync(Appointment appointment, string modifiedBy)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"UPDATE APPOINTMENTS SET
                                DOCTORID        = @DoctorId,
                                PARIENTID       = @PatientId,
                                APPOINTMENTDATE = @AppointmentDate,
                                APPOINTMENTTIME = @AppointmentTime,
                                STATUS          = @Status,
                                NOTES           = @Notes,
                                MODIFIEDON      = CURRENT_TIMESTAMP,
                                MODIFIEDBY      = @ModifiedBy
                              WHERE ID = @Id";
        await connection.ExecuteAsync(sql, new
        {
            appointment.Id,
            appointment.DoctorId,
            appointment.PatientId,
            AppointmentDate = appointment.AppointmentDate.Date,
            appointment.AppointmentTime,
            appointment.Status,
            appointment.Notes,
            ModifiedBy = modifiedBy
        });
    }

    /// <summary>SOFT DELETE - записот останува во базата (медицинска историја мора да се зачува).</summary>
    public async Task DeleteAsync(int id, string modifiedBy)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"UPDATE APPOINTMENTS
                              SET ISDELETED  = TRUE,
                                  MODIFIEDON = CURRENT_TIMESTAMP,
                                  MODIFIEDBY = @ModifiedBy
                              WHERE ID = @Id";
        await connection.ExecuteAsync(sql, new { Id = id, ModifiedBy = modifiedBy });
    }

    /// <summary>HARD DELETE - трајно го отстранува редот. Го користи Doctor кога брише сопствен слободен слот.</summary>
    public async Task HardDeleteAsync(int id)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = "DELETE FROM APPOINTMENTS WHERE ID = @Id";
        await connection.ExecuteAsync(sql, new { Id = id });
    }

    /// <summary>Го доделува пациент на слободен слот и статусот го менува во Booked.</summary>
    public async Task BookFreeSlotAsync(int id, int patientId, string modifiedBy)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"UPDATE APPOINTMENTS
                              SET PARIENTID  = @PatientId,
                                  STATUS     = @Status,
                                  MODIFIEDON = CURRENT_TIMESTAMP,
                                  MODIFIEDBY = @ModifiedBy
                              WHERE ID = @Id";
        await connection.ExecuteAsync(sql, new
        {
            Id = id,
            PatientId = patientId,
            Status = AppointmentStatus.Booked,
            ModifiedBy = modifiedBy
        });
    }

    /// <summary>Го ослободува термин (Patient откажување) - PatientId се враќа на NULL, статус Free.</summary>
    public async Task ReleaseSlotAsync(int id, string modifiedBy)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"UPDATE APPOINTMENTS
                              SET PARIENTID  = NULL,
                                  STATUS     = @Status,
                                  MODIFIEDON = CURRENT_TIMESTAMP,
                                  MODIFIEDBY = @ModifiedBy
                              WHERE ID = @Id";
        await connection.ExecuteAsync(sql, new
        {
            Id = id,
            Status = AppointmentStatus.Free,
            ModifiedBy = modifiedBy
        });
    }

    public async Task<Appointment?> GetFreeSlotAsync(int doctorId, DateTime date, TimeSpan time)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"SELECT ID, DOCTORID, PARIENTID AS PATIENTID, APPOINTMENTDATE, APPOINTMENTTIME, STATUS, NOTES
                              FROM APPOINTMENTS
                              WHERE ISDELETED = FALSE AND DOCTORID = @DoctorId
                                AND APPOINTMENTDATE = @Date AND APPOINTMENTTIME = @Time
                                AND STATUS = @Status";
        return await connection.QueryFirstOrDefaultAsync<Appointment>(sql, new
        {
            DoctorId = doctorId,
            Date = date.Date,
            Time = time,
            Status = AppointmentStatus.Free
        });
    }

    public async Task<IEnumerable<TimeSpan>> GetFreeSlotTimesAsync(int doctorId, DateTime date)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"SELECT APPOINTMENTTIME FROM APPOINTMENTS
                              WHERE ISDELETED = FALSE AND DOCTORID = @DoctorId
                                AND APPOINTMENTDATE = @Date AND STATUS = @Status
                              ORDER BY APPOINTMENTTIME";
        return await connection.QueryAsync<TimeSpan>(sql, new
        {
            DoctorId = doctorId,
            Date = date.Date,
            Status = AppointmentStatus.Free
        });
    }

    public async Task<IEnumerable<DaySlotSummary>> GetMonthSlotSummaryAsync(int? doctorId, string? specialty, DateTime monthStart, DateTime monthEnd)
    {
        using var connection = _connectionFactory.CreateConnection();
        var sb = new StringBuilder(@"
            SELECT
                a.APPOINTMENTDATE AS ""DATE"",
                SUM(CASE WHEN a.STATUS = 'Free' THEN 1 ELSE 0 END) AS FREECOUNT,
                COUNT(*) AS TOTALCOUNT
            FROM APPOINTMENTS a
            JOIN DOCTORS d ON d.ID = a.DOCTORID
            WHERE a.ISDELETED = FALSE
              AND a.STATUS IN ('Free', 'Booked', 'Completed')
              AND a.APPOINTMENTDATE >= @MonthStart AND a.APPOINTMENTDATE <= @MonthEnd");
        var p = new DynamicParameters();
        p.Add("MonthStart", monthStart.Date);
        p.Add("MonthEnd", monthEnd.Date);

        if (doctorId.HasValue)
        {
            sb.Append(" AND a.DOCTORID = @DoctorId");
            p.Add("DoctorId", doctorId.Value);
        }
        if (!string.IsNullOrWhiteSpace(specialty))
        {
            sb.Append(" AND d.SPECIALTY = @Specialty");
            p.Add("Specialty", specialty);
        }

        sb.Append(" GROUP BY a.APPOINTMENTDATE");

        return await connection.QueryAsync<DaySlotSummary>(sb.ToString(), p);
    }

    public async Task UpdateStatusAsync(int id, string newStatus, string modifiedBy, string? notes = null)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"UPDATE APPOINTMENTS
                              SET STATUS     = @Status,
                                  NOTES      = COALESCE(@Notes, NOTES),
                                  MODIFIEDON = CURRENT_TIMESTAMP,
                                  MODIFIEDBY = @ModifiedBy
                              WHERE ID = @Id";
        await connection.ExecuteAsync(sql, new { Id = id, Status = newStatus, Notes = notes, ModifiedBy = modifiedBy });
    }

    public async Task<bool> HasConflictAsync(int doctorId, DateTime date, TimeSpan time, int excludeId)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"SELECT COUNT(*) FROM APPOINTMENTS
                              WHERE ISDELETED = FALSE AND DOCTORID = @DoctorId
                                AND APPOINTMENTDATE = @Date AND APPOINTMENTTIME = @Time
                                AND STATUS <> @Cancelled
                                AND ID <> @ExcludeId";
        var count = await connection.ExecuteScalarAsync<int>(sql, new
        {
            DoctorId = doctorId,
            Date = date.Date,
            Time = time,
            Cancelled = AppointmentStatus.Cancelled,
            ExcludeId = excludeId
        });
        return count > 0;
    }

    public async Task<IEnumerable<TimeSpan>> GetBookedTimesAsync(int doctorId, DateTime date)
    {
        using var connection = _connectionFactory.CreateConnection();
        const string sql = @"SELECT APPOINTMENTTIME FROM APPOINTMENTS
                              WHERE ISDELETED = FALSE AND DOCTORID = @DoctorId
                                AND APPOINTMENTDATE = @Date AND STATUS <> @Cancelled";
        return await connection.QueryAsync<TimeSpan>(sql, new
        {
            DoctorId = doctorId,
            Date = date.Date,
            Cancelled = AppointmentStatus.Cancelled
        });
    }

    public async Task<IEnumerable<Appointment>> GetPatientAppointmentsAsync(int patientId, bool upcomingOnly)
    {
        using var connection = _connectionFactory.CreateConnection();

        var sql = $@"
            SELECT {SelectColumns}
            {FromJoinSql}
            WHERE a.ISDELETED = FALSE AND a.PARIENTID = @PatientId
              AND {(upcomingOnly ? "a.STATUS = 'Booked'" : "a.STATUS IN ('Completed', 'Cancelled')")}
            ORDER BY a.APPOINTMENTDATE {(upcomingOnly ? "ASC" : "DESC")}, a.APPOINTMENTTIME ASC";

        return await connection.QueryAsync<Appointment>(sql, new { PatientId = patientId });
    }
}
