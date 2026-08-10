using ClinicMvc.Models.Api;
using ClinicMvc.Repositories;
using ClinicMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicMvc.Controllers.Api;

/// <summary>
/// JSON API за најава - враќа JWT токен наместо cookie. Клиентот (Postman, мобилна
/// апликација и сл.) го праќа токенот во "Authorization: Bearer {token}" header на
/// секое понатамошно барање кон /api/... контролерите.
/// </summary>
[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public class AuthApiController : ControllerBase
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;

    public AuthApiController(IUserRepository userRepository, IPasswordHasher passwordHasher, IJwtTokenService jwtTokenService)
    {
        _userRepository  = userRepository;
        _passwordHasher  = passwordHasher;
        _jwtTokenService = jwtTokenService;
    }

    /// <summary>POST /api/auth/login - ги проверува кориснички податоци и враќа JWT токен.</summary>
    [HttpPost("login")]
    public async Task<IActionResult> Login(ApiLoginRequest request)
    {
        var user = await _userRepository.GetByUsernameAsync(request.Username);

        // Иста порака за "нема корисник" и "погрешна лозинка" - не откриваме дали
        // корисничкото ime постои (безбедносна практика, исто како и MVC најавата).
        if (user == null || !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
            return Unauthorized(new ApiErrorResponse { Errors = new[] { "Погрешно корисничко ime или лозинка." } });

        if (!user.EmailConfirmed)
            return Unauthorized(new ApiErrorResponse { Errors = new[] { "Сметката сè уште не е потврдена. Проверете ја вашата е-пошта." } });

        var (token, expiresAt) = _jwtTokenService.GenerateToken(user);

        return Ok(new ApiLoginResponse
        {
            Token = token,
            ExpiresAt = expiresAt,
            Username = user.Username,
            Role = user.Role,
            DoctorId = user.DoctorId,
            PatientId = user.PatientId
        });
    }
}
