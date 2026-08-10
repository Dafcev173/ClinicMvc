namespace ClinicMvc.Models;

/// <summary>
/// Претставува едно слободно време за конкретен доктор на конкретен датум.
/// Ова НЕ е зачуван ред во базата - се пресметува динамички (стандардно работно
/// време 08:00-16:00 на секои 30 минути, минус времињата кои веќе се закажани
/// за тој доктор на тој датум).
/// </summary>
public class FreeSlot
{
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string? DoctorSpecialty { get; set; }
    public DateTime Date { get; set; }
    public TimeSpan Time { get; set; }
}

/// <summary>
/// Филтри за пребарување слободни термини - Лекар, Датум (задолжителен - слободните
/// времиња се пресметуваат за конкретен датум), опционо Специјалност.
/// </summary>
public class FreeSlotsFilter
{
    public int? DoctorId { get; set; }
    public string? Specialty { get; set; }
    public DateTime? Date { get; set; }
}

/// <summary>
/// Сумарен преглед за еден датум во месечниот календар на пациентскиот портал -
/// колку слотови се слободни и колку вкупно постојат за тој датум (сите доктори/филтер).
/// </summary>
public class DaySlotSummary
{
    public DateTime Date { get; set; }
    public int FreeCount { get; set; }
    public int TotalCount { get; set; }
}
