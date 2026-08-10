namespace ClinicMvc.Services;

/// <summary>
/// Поставки за JWT токени - се читаат од секцијата "Jwt" во appsettings.json.
/// ВАЖНО: "Key" мора да биде долг случаен тајна вредност (најмалку 32 карактери) и
/// НИКОГАШ не смее да се копира во јавен repository со реалната вредност - во продукција
/// се поставува преку environment variable (Jwt__Key) или User Secrets.
/// </summary>
public class JwtSettings
{
    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public int ExpiryMinutes { get; set; } = 60;
}
