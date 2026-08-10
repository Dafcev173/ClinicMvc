namespace ClinicMvc.Services;

/// <summary>Заеднички константи за ограничувања на сметки, ги користат PatientAccountService и DoctorService.</summary>
public static class AccountLimits
{
    /// <summary>Максимален број кориснички сметки (Doctor + Patient + Administrator) кои смеат да делат иста е-пошта адреса.</summary>
    public const int MaxAccountsPerEmail = 3;
}
