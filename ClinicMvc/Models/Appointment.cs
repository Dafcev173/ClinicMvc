using System.ComponentModel.DataAnnotations;

namespace ClinicMvc.Models;

/// <summary>
/// Модел кој ги претставува податоците за термин. Одговара на табелата APPOINTMENTS
/// во Firebird базата.
///
/// Термините се закажуваат директно - или од администратор/доктор (со избор на пациент
/// од листа), или од самиот пациент преку неговиот портал (при што системот му ги
/// прикажува слободните термини за избраниот доктор/датум - пресметани динамички
/// според работното време, наспроти веќе закажаните термини - и терминот се создава
/// веднаш како Booked откако пациентот ќе избере слободно време).
/// </summary>
public class Appointment
{
    public int Id { get; set; }

    [Display(Name = "Лекар")]
    public int DoctorId { get; set; }

    [Display(Name = "Пациент")]
    public int? PatientId { get; set; }

    [Display(Name = "Датум")]
    [DataType(DataType.Date)]
    public DateTime AppointmentDate { get; set; }

    [Display(Name = "Време")]
    [DataType(DataType.Time)]
    public TimeSpan AppointmentTime { get; set; }

    /// <summary>Дозволени вредности: Booked, Completed, Cancelled (CHECK constraint)</summary>
    [Display(Name = "Статус")]
    public string Status { get; set; } = AppointmentStatus.Booked;

    [Display(Name = "Белешки")]
    public string? Notes { get; set; }

    /// <summary>Soft delete - true значи терминот е "избришан" но записот сепак постои во базата</summary>
    public bool IsDeleted { get; set; } = false;

    // Audit полиња
    public DateTime CreatedOn { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOn { get; set; }
    public string? ModifiedBy { get; set; }

    // Пополнети преку JOIN во репозиторито - само за приказ, не се зачувуваат во базата
    public string? DoctorName { get; set; }
    public string? PatientName { get; set; }
    public string? PatientEmail { get; set; }
    public string? DoctorSpecialty { get; set; }
}

/// <summary>Статусни константи за термини.</summary>
public static class AppointmentStatus
{
    /// <summary>Слободен слот - генериран од доктор, без доделен пациент (PatientId = NULL).</summary>
    public const string Free = "Free";
    public const string Booked = "Booked";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";

    public static readonly string[] All = { Free, Booked, Completed, Cancelled };
}
