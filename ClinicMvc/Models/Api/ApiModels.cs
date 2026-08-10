using System.ComponentModel.DataAnnotations;

namespace ClinicMvc.Models.Api;

/// <summary>POST /api/auth/login - барање за најава преку API-то.</summary>
public class ApiLoginRequest
{
    [Required]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

/// <summary>Одговор при успешна најава - го содржи JWT токенот кој се испраќа во сите понатамошни барања.</summary>
public class ApiLoginResponse
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public int? DoctorId { get; set; }
    public int? PatientId { get; set; }
}

/// <summary>Стандардна обвивка за листи со странирање во API одговорите.</summary>
public class ApiPagedResult<T>
{
    public IEnumerable<T> Items { get; set; } = Enumerable.Empty<T>();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}

/// <summary>POST /api/appointments/book - пациентот резервира слободно време директно преку API.</summary>
public class ApiBookAppointmentRequest
{
    [Required]
    public int DoctorId { get; set; }

    [Required]
    public DateTime Date { get; set; }

    [Required]
    public TimeSpan Time { get; set; }
}

/// <summary>POST /api/appointments/{id}/cancel - опционална причина за откажување.</summary>
public class ApiCancelAppointmentRequest
{
    public string? Reason { get; set; }
}

/// <summary>POST /api/appointments/{id}/complete - опционални белешки од прегледот.</summary>
public class ApiCompleteAppointmentRequest
{
    public string? Notes { get; set; }
}

/// <summary>Едноставна обвивка за грешки - конзистентна низ целото API.</summary>
public class ApiErrorResponse
{
    public IEnumerable<string> Errors { get; set; } = Enumerable.Empty<string>();
}
