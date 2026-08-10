using System.ComponentModel.DataAnnotations;

namespace ClinicMvc.Models;

/// <summary>
/// Модел кој ги претставува податоците за доктор.
/// Одговара на табелата DOCTORS во Firebird базата.
/// </summary>
public class Doctor
{
    /// <summary>Уникатен идентификатор - auto-increment во базата</summary>
    public int Id { get; set; }

    /// <summary>Ime на докторот - задолжително поле</summary>
    [Required(ErrorMessage = "Името е задолжително")]
    [Display(Name = "Ime")]
    public string FirstName { get; set; } = string.Empty;

    /// <summary>Презиме на докторот - задолжително поле</summary>
    [Required(ErrorMessage = "Презимето е задолжително")]
    [Display(Name = "Презиме")]
    public string LastName { get; set; } = string.Empty;

    /// <summary>Медицинска специјалност на докторот</summary>
    [Display(Name = "Специјалност")]
    public string? Specialty { get; set; }

    /// <summary>Телефонски број за контакт</summary>
    [Display(Name = "Телефон")]
    public string? Phone { get; set; }

    /// <summary>Дали докторот е активен и може да закажува термини</summary>
    [Display(Name = "Активен")]
    public bool IsActive { get; set; } = true;

    /// <summary>Soft delete - true значи докторот е "избришан" но записот сепак постои во базата</summary>
    public bool IsDeleted { get; set; } = false;

    /// <summary>Почеток на работното време на докторот (пр. 08:00). Секој доктор може да го конфигурира сам.</summary>
    [Display(Name = "Почеток на работно време")]
    public TimeSpan WorkStart { get; set; } = new TimeSpan(8, 0, 0);

    /// <summary>
    /// Крај на работното време на докторот (пр. 16:00). Ако е помал или еднаков на WorkStart
    /// (пр. смена 16:00-00:00), се третира како продолжување во наредниот ден.
    /// </summary>
    [Display(Name = "Крај на работно време")]
    public TimeSpan WorkEnd { get; set; } = new TimeSpan(16, 0, 0);

    /// <summary>Должина на еден термински слот во минути. Дозволени: 5, 10, 15, 20, 25, 30, 60.</summary>
    [Display(Name = "Должина на термин (мин.)")]
    public int SlotDurationMinutes { get; set; } = 30;

    // Audit полиња - кој и кога креирал/изменил
    public DateTime CreatedOn { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOn { get; set; }
    public string? ModifiedBy { get; set; }

    /// <summary>
    /// Пресметано поле - целосно ime на докторот.
    /// Не се зачувува во базата, само за приказ.
    /// </summary>
    public string FullName => $"{FirstName} {LastName}";
}
