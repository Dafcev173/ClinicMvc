using ClinicMvc.Models;

namespace ClinicMvc.Repositories;

/// <summary>
/// Интерфејс за репозиториумот на корисници (за автентикација и авторизација).
/// </summary>
public interface IUserRepository
{
    /// <summary>Го враќа корисникот според корисничко ime - се користи при најава</summary>
    Task<User?> GetByUsernameAsync(string username);

    /// <summary>Го враќа корисникот според е-пошта - се користи за проверка на дупликати.</summary>
    Task<User?> GetByEmailAsync(string email);

    /// <summary>Ги враќа СИТЕ кориснички сметки со дадената е-пошта (до 3 - сметките можат да делат е-пошта).</summary>
    Task<IEnumerable<User>> GetAllByEmailAsync(string email);

    /// <summary>
    /// Број колку сметки веќе постојат со дадената е-пошта. Се користи за да се
    /// дозволат до 3 сметки по е-пошта адреса (наместо строга уникатност).
    /// </summary>
    Task<int> CountByEmailAsync(string email);

    /// <summary>Странирана листа на кориснички сметки. page почнува од 1.</summary>
    Task<IEnumerable<User>> GetPagedAsync(int page, int pageSize);

    /// <summary>Вкупен број кориснички сметки.</summary>
    Task<int> CountAsync();

    Task<User?> GetByIdAsync(int id);
    Task<int> CreateAsync(User user);
    Task DeleteAsync(int id);

    /// <summary>Ја менува само лозинката на корисникот - се користи при ресетирање лозинка.</summary>
    Task UpdatePasswordAsync(int id, string newPasswordHash, string modifiedBy);

    /// <summary>Го означува е-поштата на корисникот како потврдена (по клик на линкот за потврда).</summary>
    Task ConfirmEmailAsync(int userId);

    /// <summary>Ја враќа корисничката сметка поврзана со конкретен доктор - се користи за е-пошта известувања.</summary>
    Task<User?> GetByDoctorIdAsync(int doctorId);

    /// <summary>Ја враќа корисничката сметка поврзана со конкретен пациент - се користи за е-пошта известувања.</summary>
    Task<User?> GetByPatientIdAsync(int patientId);
}
