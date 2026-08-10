using System.Text;
using ClinicMvc.Data;
using ClinicMvc.Middleware;
using ClinicMvc.Repositories;
using ClinicMvc.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// ── JWT поставки - потребни ПРЕД да се конфигурира автентикацијата подолу ──
var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("Jwt"));

// MVC - со глобален филтер кој бара најава за СИТЕ акции по default.
// Политиката НЕ наведува експлицитна шема - користи ја default шемата (Cookie) за
// МВЦ страниците. API контролерите (Controllers/Api/...) веќе имаат сопствен
// [Authorize(AuthenticationSchemes = "Bearer")] на контролер/акција ниво, кој кога
// ќе се комбинира со оваа глобална политика (без експлицитна шема), резултира точно
// со Bearer-only барање за нив - без да влијае на Cookie-базираните МВЦ страници.
// (Претходно овде беа наведени И Cookie И Bearer заедно, што предизвикуваше секоја
// не-најавена посета на обична страница да добие 401 наместо редирект кон Login -
// бидејќи JWT Bearer шемата секогаш одговара со 401, дури и на страници кои воопшто
// не се дел од API-то.)
// Контролери/акции означени со [AllowAnonymous] (Login, AccessDenied, Error, API Login) остануваат отворени.
builder.Services.AddControllersWithViews(options =>
{
    var policy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(policy));
});

// Потребно за да ICurrentUserService може да пристапи до HttpContext
builder.Services.AddHttpContextAccessor();

// Firebird конекција
builder.Services.AddSingleton<IDbConnectionFactory, FirebirdConnectionFactory>();

// Репозитории
builder.Services.AddScoped<IDoctorRepository, DoctorRepository>();
builder.Services.AddScoped<IPatientRepository, PatientRepository>();
builder.Services.AddScoped<IAppointmentRepository, AppointmentRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IAuditLogRepository, AuditLogRepository>();
builder.Services.AddScoped<IEmailConfirmationTokenRepository, EmailConfirmationTokenRepository>();

// Сервиси за автентикација/авторизација
builder.Services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();

// ── Е-пошта - поставките доаѓаат од секцијата "Smtp" (appsettings / User Secrets / env vars) ──
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddScoped<IEmailConfirmationService, EmailConfirmationService>();

// Services слој - ја содржи бизнис логиката, контролерите само ги повикуваат
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<IDoctorService, DoctorService>();
builder.Services.AddScoped<IPatientAccountService, PatientAccountService>();
builder.Services.AddScoped<IExportService, ExportService>();

// Логер за грешки
builder.Services.AddSingleton<IErrorLogger, FileErrorLogger>();

// ── Автентикација ──
// Cookie-based за MVC веб апликацијата (default) + JWT Bearer за JSON API-то (/api/...).
// Двете шеми постојат едновремено - контролерите избираат која ја користат преку
// [Authorize(AuthenticationSchemes = ...)] или преку глобалната политика погоре.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath        = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan   = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        // За API-налик барања (AJAX/JSON) кон MVC контролерите, врати 401/403 наместо
        // редирект кон Login страницата - AJAX повиците веќе го проверуваат HTTP статусот.
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    })
    .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
    {
        // MapInboundClaims = false - ги задржува Claim типовите точно како што се издадени
        // во JwtTokenService (ClaimTypes.Role, ClaimTypes.Name итн.), без автоматско
        // преименување, за да ICurrentUserService работи идентично со cookie-автентикацијата.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
                string.IsNullOrWhiteSpace(jwtSettings.Key) ? "DEV-ONLY-PLACEHOLDER-KEY-CHANGE-ME-32CHARS" : jwtSettings.Key)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });

// ── Авторизација - улогите се проверуваат преку [Authorize(Roles = "...")] во контролерите ──
builder.Services.AddAuthorization();

// ── Swagger/OpenAPI - интерактивна документација за /api/... на /swagger.
//    Копчето "Authorize" во UI-то прифаќа JWT токен добиен од POST /api/auth/login. ──
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "ClinicMvc API",
        Version = "v1",
        Description = "JSON API за Clinic Management System - термини, доктори, пациенти. " +
                       "Прво повикајте POST /api/auth/login за да добиете JWT токен, потоа кликнете " +
                       "'Authorize' погоре и внесете 'Bearer {токен}'."
    });

    var jwtScheme = new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Description = "Внесете: Bearer {вашиот JWT токен}"
    };
    options.AddSecurityDefinition("Bearer", jwtScheme);
    options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        { jwtScheme, Array.Empty<string>() }
    });
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// ── Swagger UI на /swagger - интерактивно тестирање на API-то ──
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "ClinicMvc API v1");
});

app.UseGlobalExceptionHandling();

// ВАЖНО: Authentication МОРА да е пред Authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
