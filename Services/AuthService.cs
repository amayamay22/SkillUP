using SkillUp.Controls;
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

    /// <summary>
    /// Этап 4.5 — обновить профиль текущего пользователя (имя + класс) и освежить сессию.
    /// Не трогает email/пароль/роль. Событие Changed.
    /// </summary>
    public (bool Ok, string? Error) UpdateProfile(string name, int? grade)
    {
        if (CurrentUser is null)
            return (false, "Нужно войти в аккаунт.");

        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return (false, "Введите имя.");

        if (grade is < 1 or > 11)
            return (false, "Класс должен быть от 1 до 11.");

        _users.UpdateProfile(CurrentUser.Id, name, grade);

        // перечитать из БД, чтобы сессия совпадала с сохранённым
        CurrentUser = _users.GetById(CurrentUser.Id) ?? CurrentUser;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Сменить аватар текущего пользователя (ключ пресета из AvatarCatalog; "" = инициалы).</summary>
    public (bool Ok, string? Error) UpdateAvatar(string? avatarKey)
    {
        if (CurrentUser is null)
            return (false, "Нужно войти в аккаунт.");

        var key = (avatarKey ?? string.Empty).Trim();
        if (!AvatarCatalog.IsValidKey(key))
            return (false, "Такой аватар недоступен.");

        _users.UpdateAvatar(CurrentUser.Id, key);
        CurrentUser = _users.GetById(CurrentUser.Id) ?? CurrentUser;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Сменить email текущего пользователя. Валидация + уникальность + нормализация. Событие Changed.</summary>
    public (bool Ok, string? Error) ChangeEmail(string newEmail)
    {
        if (CurrentUser is null) return (false, "Нужно войти в аккаунт.");

        newEmail = newEmail.Trim();
        if (!IsValidEmail(newEmail)) return (false, "Введите корректный email.");

        var id = CurrentUser.Id;
        if (_users.EmailExistsForOther(newEmail, id)) return (false, "Пользователь с таким email уже существует.");

        _users.UpdateEmail(id, newEmail);
        CurrentUser = _users.GetById(id) ?? CurrentUser;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Сменить пароль текущего пользователя. Проверка текущего + мин. длина + PBKDF2. Событие Changed.</summary>
    public (bool Ok, string? Error) ChangePassword(string currentPassword, string newPassword)
    {
        if (CurrentUser is null) return (false, "Нужно войти в аккаунт.");

        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
            return (false, "Введите текущий и новый пароль.");

        if (!PasswordHasher.Verify(currentPassword, CurrentUser.PasswordHash, CurrentUser.PasswordSalt))
            return (false, "Неверный текущий пароль.");

        if (newPassword.Length < 4)
            return (false, "Новый пароль должен быть не короче 4 символов.");

        var id = CurrentUser.Id;
        var (hash, salt) = PasswordHasher.Hash(newPassword);
        _users.UpdatePassword(id, hash, salt);
        CurrentUser = _users.GetById(id) ?? CurrentUser;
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
