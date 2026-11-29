using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Аутентификация и текущий пользователь сессии.
/// </summary>
public sealed class AuthService
{
    public static AuthService Instance { get; } = new();

    private readonly UserRepository _users;

    private AuthService()
    {
        _users = new UserRepository(DatabaseService.Instance);
    }

    public User? CurrentUser { get; private set; }
    public bool IsAuthenticated => CurrentUser is not null;

    /// <summary>Событие изменения состояния входа.</summary>
    public event Action? Changed;

    /// <summary>Регистрация нового пользователя + автоматический вход.</summary>
    public (bool Ok, string? Error) Register(string name, string email, string password, UserRole role = UserRole.Student, int? grade = null)
    {
        name = name.Trim();
        email = email.Trim();

        if (string.IsNullOrWhiteSpace(name))
            return (false, "Введите имя.");
        if (!IsValidEmail(email))
            return (false, "Введите корректный email.");
        if (string.IsNullOrEmpty(password) || password.Length < 4)
            return (false, "Пароль должен быть не короче 4 символов.");
        if (_users.EmailExists(email))
            return (false, "Пользователь с таким email уже существует.");

        var (hash, salt) = PasswordHasher.Hash(password);
        var user = _users.Create(name, email, hash, salt, role, grade);

        CurrentUser = user;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Вход по email + паролю.</summary>
    public (bool Ok, string? Error) Login(string email, string password)
    {
        email = email.Trim();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            return (false, "Введите email и пароль.");

        var user = _users.FindByEmail(email);
        if (user is null || !PasswordHasher.Verify(password, user.PasswordHash, user.PasswordSalt))
            return (false, "Неверный email или пароль.");

        CurrentUser = user;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Выход: очистка сессии.</summary>
    public void Logout()
    {
        CurrentUser = null;
        Changed?.Invoke();
    }

    private static bool IsValidEmail(string email)
    {
        // простая проверка формата без внешних зависимостей
        if (string.IsNullOrWhiteSpace(email)) return false;
        var at = email.IndexOf('@');
        if (at <= 0 || at != email.LastIndexOf('@')) return false;
        var dot = email.IndexOf('.', at);
        return dot > at + 1 && dot < email.Length - 1;
    }
}
