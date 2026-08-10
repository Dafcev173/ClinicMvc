using ClinicMvc.Models;

namespace ClinicMvc.Services;

/// <summary>Генерира JWT токени за автентикација на API-то (одделно од cookie-автентикацијата на MVC делот).</summary>
public interface IJwtTokenService
{
    /// <summary>Генерира потпишан JWT токен со Claims идентични на cookie-автентикацијата (Username, Role, DoctorId/PatientId).</summary>
    (string Token, DateTime ExpiresAt) GenerateToken(User user);
}
