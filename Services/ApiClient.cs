using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>Результат обращения к центральному серверу (без исключений наружу).</summary>
public readonly record struct ApiResult<T>(bool Ok, T? Data, string? Error, bool NetworkError, int StatusCode)
{
    public static ApiResult<T> Success(T data, int statusCode = 200) => new(true, data, null, false, statusCode);
    public static ApiResult<T> Fail(string error, bool networkError = false, int statusCode = 0)
        => new(false, default, error, networkError, statusCode);
}

/// <summary>
/// HTTP-клиент центрального сервера SkillUp.
/// Синхронный: вызовы выполняются из UI-потока и имеют короткий таймаут.
/// </summary>
public sealed class ApiClient
{
    public static ApiClient Instance { get; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(4),
    };

    private ApiClient() { }

    /// <summary>JWT текущей удалённой сессии (null = локальный режим).</summary>
    public string? Token { get; set; }

    public bool IsEnabled => SettingsService.Instance.Settings.UseServer;

    public string BaseUrl => (SettingsService.Instance.Settings.ApiUrl ?? string.Empty)
        .Trim()
        .TrimEnd('/');

    public string AdminKey => SettingsService.Instance.Settings.SyncKey ?? string.Empty;

    private DateTime _lastDiscoveryUtc = DateTime.MinValue;

    /// <summary>
    /// Найти сервер в локальной сети и автоматически прописать его адрес.
    /// Вызывается при ошибке связи и из настроек.
    /// </summary>
    public DiscoveredServer? TryDiscoverServer(bool force = false)
    {
        if (!force
            && ServerDiscovery.LastFound is not null
            && DateTime.UtcNow - _lastDiscoveryUtc < TimeSpan.FromSeconds(8))
        {
            return ServerDiscovery.LastFound;
        }

        _lastDiscoveryUtc = DateTime.UtcNow;

        try
        {
            var found = ServerDiscovery.Find();
            if (found is null) return null;

            if (!string.Equals(BaseUrl, found.Url, StringComparison.OrdinalIgnoreCase))
                SettingsService.Instance.Update(s => s.ApiUrl = found.Url);

            return found;
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------------
    // Служебные
    // ------------------------------------------------------------------
    public ApiResult<ApiHealth> Health()
        => Send<ApiHealth>(HttpMethod.Get, "/api/health", body: null, authorized: false);

    /// <summary>Подробный статус сервера: версия, время работы, размер базы, роли.</summary>
    public ApiResult<ApiServerStatus> Status()
        => Send<ApiServerStatus>(HttpMethod.Get, "/api/status", body: null, authorized: false);

    /// <summary>
    /// Скачать резервную копию базы сервера (нужен ключ администратора).
    /// Возвращает путь к сохранённому файлу или текст ошибки.
    /// </summary>
    public (string? FilePath, string? Error) DownloadBackup(string directory)
    {
        if (!IsEnabled)
            return (null, "Сервер отключён в настройках.");

        var baseUrl = BaseUrl;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
            return (null, "Некорректный адрес сервера.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, "api/admin/backup"));
            if (!string.IsNullOrWhiteSpace(AdminKey))
                request.Headers.TryAddWithoutValidation("X-Admin-Key", AdminKey);

            using var response = _http.Send(request);
            if (!response.IsSuccessStatusCode)
            {
                var error = ParseError(response.Content.ReadAsStringAsync().GetAwaiter().GetResult())
                            ?? $"Сервер вернул код {(int)response.StatusCode}.";
                return (null, error);
            }

            var bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            if (bytes.Length == 0)
                return (null, "Сервер вернул пустой файл резервной копии.");

            Directory.CreateDirectory(directory);
            var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                           ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                           ?? $"skillup-server-{DateTime.Now:yyyyMMdd-HHmmss}.db";
            foreach (var c in Path.GetInvalidFileNameChars())
                fileName = fileName.Replace(c, '_');

            var path = Path.Combine(directory, fileName);
            File.WriteAllBytes(path, bytes);
            return (path, null);
        }
        catch (Exception ex)
        {
            return (null, $"Не удалось скачать резервную копию: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------
    // Аутентификация
    // ------------------------------------------------------------------
    public ApiResult<ApiAuthResponse> Register(
        string name,
        string email,
        string password,
        UserRole role,
        int? grade)
        => Send<ApiAuthResponse>(HttpMethod.Post, "/api/auth/register", new
        {
            name,
            email,
            password,
            role = (int)role,
            grade,
        }, authorized: false);

    public ApiResult<ApiAuthResponse> Login(string email, string password)
        => Send<ApiAuthResponse>(HttpMethod.Post, "/api/auth/login", new
        {
            email,
            password,
        }, authorized: false);

    public ApiResult<ApiUser> Me()
        => Send<ApiUser>(HttpMethod.Get, "/api/auth/me", body: null, authorized: true);

    // ------------------------------------------------------------------
    // Профиль
    // ------------------------------------------------------------------
    public ApiResult<ApiUser> UpdateProfile(string name, int? grade)
        => Send<ApiUser>(HttpMethod.Put, "/api/users/me", new { name, grade }, authorized: true);

    public ApiResult<ApiUser> UpdateAvatar(string avatarKey)
        => Send<ApiUser>(HttpMethod.Put, "/api/users/me/avatar", new { avatarKey }, authorized: true);

    public ApiResult<ApiUser> ChangeEmail(string email)
        => Send<ApiUser>(HttpMethod.Put, "/api/users/me/email", new { email }, authorized: true);

    public ApiResult<ApiChangePasswordResult> ChangePassword(string currentPassword, string newPassword)
        => Send<ApiChangePasswordResult>(HttpMethod.Put, "/api/users/me/password",
            new { currentPassword, newPassword }, authorized: true);

    // ------------------------------------------------------------------
    // Администрирование / синхронизация
    // ------------------------------------------------------------------
    public ApiResult<List<ApiUser>> ListUsers(string? adminKey = null)
        => Send<List<ApiUser>>(HttpMethod.Get, "/api/users", body: null, authorized: false,
            adminKey: adminKey ?? AdminKey);

    public ApiResult<ApiImportResult> ImportUsers(
        IEnumerable<ApiImportUser> users,
        string? adminKey = null)
        => Send<ApiImportResult>(HttpMethod.Post, "/api/users/import", new { users },
            authorized: false, adminKey: adminKey ?? AdminKey);

    public ApiResult<ApiDeleteResult> DeleteUser(int id, string? adminKey = null)
        => Send<ApiDeleteResult>(HttpMethod.Delete, $"/api/users/{id}", body: null,
            authorized: false, adminKey: adminKey ?? AdminKey);

    // ------------------------------------------------------------------
    // Транспорт
    // ------------------------------------------------------------------
    private ApiResult<T> Send<T>(
        HttpMethod method,
        string path,
        object? body,
        bool authorized,
        string? adminKey = null,
        bool allowDiscovery = true)
    {
        if (!IsEnabled)
            return ApiResult<T>.Fail("Сервер отключён в настройках.");

        var baseUrl = BaseUrl;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            return ApiResult<T>.Fail("Некорректный адрес сервера. Проверьте настройки.");
        }

        try
        {
            var url = new Uri(baseUri, path.TrimStart('/'));
            using var request = new HttpRequestMessage(method, url);

            if (authorized && !string.IsNullOrWhiteSpace(Token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);

            if (!string.IsNullOrWhiteSpace(adminKey))
                request.Headers.TryAddWithoutValidation("X-Admin-Key", adminKey);

            if (body is not null)
            {
                var json = JsonSerializer.Serialize(body, JsonOptions);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            using var response = _http.Send(request);
            var text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

            if (!response.IsSuccessStatusCode)
            {
                var error = ParseError(text) ?? $"Сервер вернул код {(int)response.StatusCode}.";
                return ApiResult<T>.Fail(error, networkError: false, statusCode: (int)response.StatusCode);
            }

            if (string.IsNullOrWhiteSpace(text))
                return ApiResult<T>.Success(default!, (int)response.StatusCode);

            var data = JsonSerializer.Deserialize<T>(text, JsonOptions);
            return data is null
                ? ApiResult<T>.Fail("Сервер вернул пустой ответ.")
                : ApiResult<T>.Success(data, (int)response.StatusCode);
        }
        catch (TaskCanceledException)
        {
            if (allowDiscovery && TryDiscoverServer() is not null)
                return Send<T>(method, path, body, authorized, adminKey, allowDiscovery: false);

            return ApiResult<T>.Fail(
                $"Сервер {baseUrl} не отвечает. Проверьте, запущен ли SkillUp.Server.",
                networkError: true);
        }
        catch (HttpRequestException ex)
        {
            if (allowDiscovery && TryDiscoverServer() is not null)
                return Send<T>(method, path, body, authorized, adminKey, allowDiscovery: false);

            return ApiResult<T>.Fail(
                $"Нет связи с сервером {baseUrl}: {ex.Message}",
                networkError: true);
        }
        catch (Exception ex)
        {
            return ApiResult<T>.Fail($"Ошибка обращения к серверу: {ex.Message}", networkError: true);
        }
    }

    private static string? ParseError(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

            if (doc.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.String)
                return error.GetString();

            if (doc.RootElement.TryGetProperty("title", out var title)
                && title.ValueKind == JsonValueKind.String)
                return title.GetString();
        }
        catch (JsonException)
        {
            // не JSON — показываем как есть, но без огромного HTML
            return json.Length <= 240 ? json : json[..240];
        }

        return null;
    }
}

// ======================================================================
// DTO сервера (camelCase приходит с сервера; читаем без учёта регистра)
// ======================================================================
public sealed class ApiHealth
{
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("service")] public string Service { get; set; } = string.Empty;
    [JsonPropertyName("version")] public string Version { get; set; } = string.Empty;
    [JsonPropertyName("users")] public int Users { get; set; }
    [JsonPropertyName("serverTime")] public DateTime ServerTime { get; set; }
}

public sealed class ApiServerStatus
{
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("service")] public string Service { get; set; } = string.Empty;
    [JsonPropertyName("version")] public string Version { get; set; } = string.Empty;
    [JsonPropertyName("startedAt")] public DateTime StartedAt { get; set; }
    [JsonPropertyName("uptimeSeconds")] public long UptimeSeconds { get; set; }
    [JsonPropertyName("uptime")] public string Uptime { get; set; } = string.Empty;
    [JsonPropertyName("users")] public int Users { get; set; }
    [JsonPropertyName("students")] public int Students { get; set; }
    [JsonPropertyName("teachers")] public int Teachers { get; set; }
    [JsonPropertyName("newUsersLast7Days")] public int NewUsersLast7Days { get; set; }
    [JsonPropertyName("databaseSizeBytes")] public long DatabaseSizeBytes { get; set; }
    [JsonPropertyName("discoveryPort")] public int DiscoveryPort { get; set; }
    [JsonPropertyName("httpPort")] public int HttpPort { get; set; }
    [JsonPropertyName("serverTime")] public DateTime ServerTime { get; set; }
}

public sealed class ApiUser
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("email")] public string Email { get; set; } = string.Empty;
    [JsonPropertyName("role")] public int Role { get; set; }
    [JsonPropertyName("grade")] public int? Grade { get; set; }
    [JsonPropertyName("avatarKey")] public string AvatarKey { get; set; } = string.Empty;
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = string.Empty;

    public DateTime CreatedAtValue => DateTime.TryParse(CreatedAt, out var value)
        ? value.ToUniversalTime()
        : DateTime.UtcNow;
}

public sealed class ApiAuthResponse
{
    [JsonPropertyName("token")] public string Token { get; set; } = string.Empty;
    [JsonPropertyName("user")] public ApiUser User { get; set; } = new();
}

public sealed class ApiChangePasswordResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
}

public sealed class ApiImportUser
{
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("email")] public string Email { get; set; } = string.Empty;
    [JsonPropertyName("passwordHash")] public string PasswordHash { get; set; } = string.Empty;
    [JsonPropertyName("passwordSalt")] public string PasswordSalt { get; set; } = string.Empty;
    [JsonPropertyName("role")] public int Role { get; set; }
    [JsonPropertyName("grade")] public int? Grade { get; set; }
    [JsonPropertyName("avatarKey")] public string AvatarKey { get; set; } = string.Empty;
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = string.Empty;
}

public sealed class ApiImportResult
{
    [JsonPropertyName("imported")] public int Imported { get; set; }
    [JsonPropertyName("skipped")] public int Skipped { get; set; }
    [JsonPropertyName("total")] public int Total { get; set; }
}

public sealed class ApiDeleteResult
{
    [JsonPropertyName("deleted")] public bool Deleted { get; set; }
    [JsonPropertyName("id")] public int Id { get; set; }
}
