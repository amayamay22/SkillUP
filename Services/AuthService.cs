using SkillUp.Controls;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Аутентификация и текущий пользователь сессии.
///
/// Работает в двух режимах:
///  • центральный сервер (общая база для всех компьютеров) — основной режим;
///  • локальная SQLite — резервный режим, если сервер недоступен.
///
/// После успешного входа через сервер пользователь зеркалируется в локальную БД,
/// чтобы профиль, аватар и прогресс продолжали работать через существующие сервисы.
/// </summary>
public sealed class AuthService
{
    public static AuthService Instance { get; } = new();

    private readonly UserRepository _users;
    private readonly ApiClient _api = ApiClient.Instance;

    private bool _remoteSession;

    private AuthService()
    {
        _users = new UserRepository(DatabaseService.Instance);
    }

    public User? CurrentUser { get; private set; }
    public bool IsAuthenticated => CurrentUser is not null;

    /// <summary>Текущая сессия подтверждена центральным сервером.</summary>
    public bool IsRemoteSession => _remoteSession;

    public string SessionModeLabel => _remoteSession ? "Центральный сервер" : "Локальный режим";

    /// <summary>Последнее пояснение про офлайн-режим/синхронизацию (может быть null).</summary>
    public string? LastSyncNotice { get; private set; }

    /// <summary>Событие изменения состояния входа.</summary>
    public event Action? Changed;

    // ==================================================================
    // Регистрация
    // ==================================================================
    public (bool Ok, string? Error) Register(
        string name,
        string email,
        string password,
        UserRole role = UserRole.Student,
        int? grade = null)
    {
        name = name.Trim();
        email = email.Trim();

        if (string.IsNullOrWhiteSpace(name))
            return (false, "Введите имя.");
        if (!IsValidEmail(email))
            return (false, "Введите корректный email.");
        if (string.IsNullOrEmpty(password) || password.Length < 4)
            return (false, "Пароль должен быть не короче 4 символов.");

        if (_api.IsEnabled)
        {
            var remote = _api.Register(name, email, password, role, grade);
            if (remote.Ok && remote.Data is { } data && !string.IsNullOrWhiteSpace(data.Token))
            {
                var completed = CompleteRemoteAuth(data, password, notice: null);
                if (completed.Ok) return completed;
                return completed;
            }

            if (!remote.NetworkError)
                return (false, remote.Error ?? "Не удалось зарегистрироваться.");

            // Сервер не отвечает — не теряем пользователя, создаём локальный аккаунт.
            LastSyncNotice = "Сервер недоступен: аккаунт создан локально. " +
                             "Синхронизируйте пользователей в настройках, когда сервер будет доступен.";
        }

        if (_users.EmailExists(email))
            return (false, "Пользователь с таким email уже существует.");

        var (hash, salt) = PasswordHasher.Hash(password);
        var user = _users.Create(name, email, hash, salt, role, grade);

        _api.Token = null;
        _remoteSession = false;
        CurrentUser = user;
        Changed?.Invoke();
        return (true, null);
    }

    // ==================================================================
    // Вход
    // ==================================================================
    public (bool Ok, string? Error) Login(string email, string password)
    {
        email = email.Trim();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            return (false, "Введите email и пароль.");

        var localUser = _users.FindByEmail(email);
        var localValid = localUser is not null
                         && PasswordHasher.Verify(password, localUser.PasswordHash, localUser.PasswordSalt);

        if (_api.IsEnabled)
        {
            var remote = _api.Login(email, password);
            if (remote.Ok && remote.Data is { } data && !string.IsNullOrWhiteSpace(data.Token))
                return CompleteRemoteAuth(data, password, notice: null);

            if (remote.NetworkError)
            {
                if (localValid && localUser is not null)
                {
                    _api.Token = null;
                    _remoteSession = false;
                    CurrentUser = localUser;
                    LastSyncNotice = "Сервер недоступен — выполнен локальный вход. " +
                                     "Изменения профиля сохранятся только на этом компьютере.";
                    Changed?.Invoke();
                    return (true, null);
                }

                return (false, "Сервер недоступен, а локальный аккаунт не найден. " +
                               "Проверьте подключение к серверу.");
            }

            // Сервер ответил 401, но локальные данные совпали.
            // Это старый локальный аккаунт — переносим его на сервер тем же паролем.
            if (localValid && localUser is not null && remote.StatusCode == 401)
            {
                var migrated = _api.Register(
                    localUser.Name,
                    localUser.Email,
                    password,
                    localUser.Role,
                    localUser.Grade);

                if (migrated.Ok && migrated.Data is { } migratedData)
                {
                    if (!string.IsNullOrWhiteSpace(localUser.AvatarKey))
                        _api.UpdateAvatar(localUser.AvatarKey);

                    return CompleteRemoteAuth(
                        migratedData,
                        password,
                        notice: "Локальный аккаунт перенесён на центральный сервер.");
                }

                if (migrated.NetworkError)
                {
                    _api.Token = null;
                    _remoteSession = false;
                    CurrentUser = localUser;
                    LastSyncNotice = "Сервер недоступен — выполнен локальный вход.";
                    Changed?.Invoke();
                    return (true, null);
                }

                return (false, migrated.Error ?? remote.Error ?? "Неверный email или пароль.");
            }

            return (false, remote.Error ?? "Неверный email или пароль.");
        }

        if (!localValid || localUser is null)
            return (false, "Неверный email или пароль.");

        _api.Token = null;
        _remoteSession = false;
        CurrentUser = localUser;
        LastSyncNotice = null;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Завершить удалённую аутентификацию и обновить локальный кэш.</summary>
    private (bool Ok, string? Error) CompleteRemoteAuth(
        ApiAuthResponse auth,
        string password,
        string? notice)
    {
        try
        {
            _api.Token = auth.Token;
            _remoteSession = true;
            LastSyncNotice = notice;

            var local = _users.UpsertFromRemote(auth.User, password);
            CurrentUser = local;
            Changed?.Invoke();
            return (true, null);
        }
        catch (Exception ex)
        {
            _api.Token = null;
            _remoteSession = false;
            return (false, $"Не удалось сохранить локальную копию аккаунта: {ex.Message}");
        }
    }

    // ==================================================================
    // Профиль
    // ==================================================================
    /// <summary>
    /// Обновить профиль текущего пользователя (имя + класс) и освежить сессию.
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

        if (_remoteSession && _api.IsEnabled)
        {
            var remote = _api.UpdateProfile(name, grade);
            if (!remote.Ok)
                return (false, Describe(remote));
        }

        _users.UpdateProfile(CurrentUser.Id, name, grade);
        CurrentUser = _users.GetById(CurrentUser.Id) ?? CurrentUser;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Сменить аватар (ключ пресета AvatarCatalog; "" = инициалы).</summary>
    public (bool Ok, string? Error) UpdateAvatar(string? avatarKey)
    {
        if (CurrentUser is null)
            return (false, "Нужно войти в аккаунт.");

        var key = (avatarKey ?? string.Empty).Trim();
        if (!AvatarCatalog.IsValidKey(key))
            return (false, "Такой аватар недоступен.");

        if (_remoteSession && _api.IsEnabled)
        {
            var remote = _api.UpdateAvatar(key);
            if (!remote.Ok)
                return (false, Describe(remote));
        }

        _users.UpdateAvatar(CurrentUser.Id, key);
        CurrentUser = _users.GetById(CurrentUser.Id) ?? CurrentUser;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Сменить email. Валидация + уникальность + сервер + локальный кэш.</summary>
    public (bool Ok, string? Error) ChangeEmail(string newEmail)
    {
        if (CurrentUser is null) return (false, "Нужно войти в аккаунт.");

        newEmail = newEmail.Trim();
        if (!IsValidEmail(newEmail)) return (false, "Введите корректный email.");

        var id = CurrentUser.Id;
        if (_users.EmailExistsForOther(newEmail, id))
            return (false, "Пользователь с таким email уже существует.");

        if (_remoteSession && _api.IsEnabled)
        {
            var remote = _api.ChangeEmail(newEmail);
            if (!remote.Ok)
                return (false, Describe(remote));
        }

        try
        {
            _users.UpdateEmail(id, newEmail);
        }
        catch (Exception ex)
        {
            return (false, $"Email изменён на сервере, но локальный кэш не обновился: {ex.Message}");
        }

        CurrentUser = _users.GetById(id) ?? CurrentUser;
        Changed?.Invoke();
        return (true, null);
    }

    /// <summary>Сменить пароль. Проверка текущего + минимум 4 символа + PBKDF2.</summary>
    public (bool Ok, string? Error) ChangePassword(string currentPassword, string newPassword)
    {
        if (CurrentUser is null) return (false, "Нужно войти в аккаунт.");

        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
            return (false, "Введите текущий и новый пароль.");

        if (newPassword.Length < 4)
            return (false, "Новый пароль должен быть не короче 4 символов.");

        if (_remoteSession && _api.IsEnabled)
        {
            var remote = _api.ChangePassword(currentPassword, newPassword);
            if (!remote.Ok)
                return (false, Describe(remote));
        }
        else if (!PasswordHasher.Verify(currentPassword, CurrentUser.PasswordHash, CurrentUser.PasswordSalt))
        {
            return (false, "Неверный текущий пароль.");
        }

        var id = CurrentUser.Id;
        var (hash, salt) = PasswordHasher.Hash(newPassword);
        _users.UpdatePassword(id, hash, salt);
        CurrentUser = _users.GetById(id) ?? CurrentUser;
        Changed?.Invoke();
        return (true, null);
    }

    // ==================================================================
    // Синхронизация локальных пользователей на сервер
    // ==================================================================
    /// <summary>
    /// Отправить всех локальных пользователей на центральный сервер.
    /// Хеши PBKDF2 совместимы, поэтому пароли не передаются в открытом виде.
    /// </summary>
    public (bool Ok, string? Error, int Imported, int Skipped, int Total) SyncLocalUsersToServer(
        string? adminKey = null)
    {
        if (!_api.IsEnabled)
            return (false, "Сервер отключён в настройках.", 0, 0, 0);

        var users = _users.GetAll();
        var payload = users.Select(u => new ApiImportUser
        {
            Name = u.Name,
            Email = u.Email,
            PasswordHash = u.PasswordHash,
            PasswordSalt = u.PasswordSalt,
            Role = (int)u.Role,
            Grade = u.Grade,
            AvatarKey = u.AvatarKey,
            CreatedAt = u.CreatedAt.ToUniversalTime().ToString("O"),
        }).ToList();

        var result = _api.ImportUsers(payload, adminKey);
        if (!result.Ok || result.Data is null)
            return (false, result.Error ?? "Не удалось синхронизировать пользователей.", 0, 0, users.Count);

        return (true, null, result.Data.Imported, result.Data.Skipped, result.Data.Total);
    }

    // ==================================================================
    // Выход
    // ==================================================================
    public void Logout()
    {
        _api.Token = null;
        _remoteSession = false;
        LastSyncNotice = null;
        CurrentUser = null;
        Changed?.Invoke();
    }

    private static string Describe<T>(ApiResult<T> result)
    {
        if (result.StatusCode == 401)
            return "Сессия истекла — войдите снова.";
        return result.Error ?? "Ошибка обращения к серверу.";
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
