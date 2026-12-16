using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Json;
using SkillUp.Server.Data;
using SkillUp.Server.Models;
using SkillUp.Server.Services;

var builder = WebApplication.CreateBuilder(args);

// ------------------------------------------------------------------
// Конфигурация. Всё можно переопределить переменными окружения.
// ------------------------------------------------------------------
var urls = Environment.GetEnvironmentVariable("SKILLUP_URLS")
           ?? builder.Configuration["Urls"]
           ?? "http://0.0.0.0:5080";
builder.WebHost.UseUrls(urls);

var dbPathRaw = Environment.GetEnvironmentVariable("SKILLUP_DB_PATH")
                ?? builder.Configuration["SkillUp:DatabasePath"]
                ?? "Data/skillup-server.db";
var dbPath = Path.IsPathRooted(dbPathRaw)
    ? dbPathRaw
    : Path.Combine(builder.Environment.ContentRootPath, dbPathRaw);

var adminKey = Environment.GetEnvironmentVariable("SKILLUP_ADMIN_KEY")
               ?? builder.Configuration["SkillUp:AdminKey"]
               ?? "skillup-admin-2026";

var jwtSecret = LoadOrCreateJwtSecret(
    builder.Environment.ContentRootPath,
    Environment.GetEnvironmentVariable("SKILLUP_JWT_SECRET"));

var jwtIssuer = builder.Configuration["SkillUp:JwtIssuer"] ?? "SkillUp.Server";
var jwtAudience = builder.Configuration["SkillUp:JwtAudience"] ?? "SkillUp.Client";
var jwtDays = int.TryParse(builder.Configuration["SkillUp:JwtLifetimeDays"], out var parsedDays)
    ? parsedDays
    : 30;

var database = new ServerDatabase(dbPath);
database.Initialize();
database.EnsureDemoUser();

// ------------------------------------------------------------------
// Автопоиск сервера в локальной сети.
// Клиенту не нужно вручную вводить IP — он находит сервер по UDP.
// ------------------------------------------------------------------
var discoveryPort = int.TryParse(builder.Configuration["SkillUp:DiscoveryPort"], out var parsedDiscoveryPort)
    ? parsedDiscoveryPort
    : DiscoveryResponder.DefaultPort;

var httpPort = 5080;
var scheme = "http";
foreach (var url in urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
{
    if (!Uri.TryCreate(url, UriKind.Absolute, out var parsedUri))
        continue;

    scheme = parsedUri.Scheme is "https" ? "https" : "http";
    if (parsedUri.Port > 0)
        httpPort = parsedUri.Port;
    break;
}

// ------------------------------------------------------------------
// Сервисы
// ------------------------------------------------------------------
builder.Services.Configure<JsonOptions>(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
});

builder.Services.AddSingleton(database);
builder.Services.AddSingleton(new TokenService(jwtSecret, jwtIssuer, jwtAudience, jwtDays));
builder.Services.AddHostedService(sp => new DiscoveryResponder(
    database,
    discoveryPort,
    httpPort,
    scheme,
    "1.0.0",
    sp.GetRequiredService<ILogger<DiscoveryResponder>>()));

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = TokenService.BuildValidationParameters(
            jwtSecret, jwtIssuer, jwtAudience);
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// ------------------------------------------------------------------
// Pipeline
// ------------------------------------------------------------------
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Необработанная ошибка API");
        if (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(new ApiError("Внутренняя ошибка сервера."));
        }
    }
});

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

// ------------------------------------------------------------------
// Служебные endpoints
// ------------------------------------------------------------------
app.MapGet("/", () => Results.Ok(new
{
    service = "SkillUp.Server",
    status = "ok",
    health = "/api/health",
    version = "1.0.0",
}));

app.MapGet("/api/health", (ServerDatabase db) => Results.Ok(new
{
    status = "ok",
    service = "SkillUp.Server",
    version = "1.0.0",
    users = db.CountUsers(),
    serverTime = DateTime.UtcNow,
}));

// ------------------------------------------------------------------
// Регистрация и вход
// ------------------------------------------------------------------
app.MapPost("/api/auth/register", (RegisterRequest request, ServerDatabase db, TokenService tokens) =>
{
    var name = (request.Name ?? string.Empty).Trim();
    var email = ServerDatabase.NormalizeEmail(request.Email);
    var password = request.Password ?? string.Empty;

    var error = ValidateName(name)
                ?? ValidateEmail(email)
                ?? ValidatePassword(password)
                ?? ValidateRole(request.Role)
                ?? ValidateGrade(request.Grade);
    if (error is not null)
        return Results.BadRequest(new ApiError(error));

    if (db.EmailExists(email))
        return Results.Conflict(new ApiError("Пользователь с таким email уже существует."));

    var (hash, salt) = PasswordHasher.Hash(password);
    var user = db.Create(name, email, hash, salt, request.Role, request.Grade);

    return Results.Ok(new AuthResponse(tokens.CreateToken(user), UserDto.From(user)));
});

app.MapPost("/api/auth/login", (LoginRequest request, ServerDatabase db, TokenService tokens) =>
{
    var email = ServerDatabase.NormalizeEmail(request.Email);
    var password = request.Password ?? string.Empty;

    if (email.Length == 0 || password.Length == 0)
        return Results.BadRequest(new ApiError("Введите email и пароль."));

    var user = db.FindByEmail(email);
    if (user is null || !PasswordHasher.Verify(password, user.PasswordHash, user.PasswordSalt))
        return Results.Json(new ApiError("Неверный email или пароль."), statusCode: StatusCodes.Status401Unauthorized);

    return Results.Ok(new AuthResponse(tokens.CreateToken(user), UserDto.From(user)));
});

app.MapGet("/api/auth/me", (ClaimsPrincipal principal, ServerDatabase db) =>
{
    var user = GetCurrentUser(principal, db);
    return user is null
        ? Results.Unauthorized()
        : Results.Ok(UserDto.From(user));
}).RequireAuthorization();

// ------------------------------------------------------------------
// Профиль текущего пользователя
// ------------------------------------------------------------------
app.MapPut("/api/users/me", (UpdateProfileRequest request, ClaimsPrincipal principal, ServerDatabase db) =>
{
    var user = GetCurrentUser(principal, db);
    if (user is null) return Results.Unauthorized();

    var name = (request.Name ?? string.Empty).Trim();
    var error = ValidateName(name) ?? ValidateGrade(request.Grade);
    if (error is not null)
        return Results.BadRequest(new ApiError(error));

    db.UpdateProfile(user.Id, name, request.Grade);
    return Results.Ok(UserDto.From(db.GetById(user.Id)!));
}).RequireAuthorization();

app.MapPut("/api/users/me/avatar", (UpdateAvatarRequest request, ClaimsPrincipal principal, ServerDatabase db) =>
{
    var user = GetCurrentUser(principal, db);
    if (user is null) return Results.Unauthorized();

    var avatar = (request.AvatarKey ?? string.Empty).Trim();
    if (avatar.Length > 40 || !Regex.IsMatch(avatar, "^[A-Za-z0-9_-]*$"))
        return Results.BadRequest(new ApiError("Некорректный ключ аватара."));

    db.UpdateAvatar(user.Id, avatar);
    return Results.Ok(UserDto.From(db.GetById(user.Id)!));
}).RequireAuthorization();

app.MapPut("/api/users/me/email", (ChangeEmailRequest request, ClaimsPrincipal principal, ServerDatabase db) =>
{
    var user = GetCurrentUser(principal, db);
    if (user is null) return Results.Unauthorized();

    var email = ServerDatabase.NormalizeEmail(request.Email);
    var error = ValidateEmail(email);
    if (error is not null)
        return Results.BadRequest(new ApiError(error));

    if (db.EmailExists(email, user.Id))
        return Results.Conflict(new ApiError("Пользователь с таким email уже существует."));

    db.UpdateEmail(user.Id, email);
    return Results.Ok(UserDto.From(db.GetById(user.Id)!));
}).RequireAuthorization();

app.MapPut("/api/users/me/password", (ChangePasswordRequest request, ClaimsPrincipal principal, ServerDatabase db) =>
{
    var user = GetCurrentUser(principal, db);
    if (user is null) return Results.Unauthorized();

    var current = request.CurrentPassword ?? string.Empty;
    var next = request.NewPassword ?? string.Empty;

    if (current.Length == 0 || next.Length == 0)
        return Results.BadRequest(new ApiError("Введите текущий и новый пароль."));

    if (!PasswordHasher.Verify(current, user.PasswordHash, user.PasswordSalt))
        return Results.BadRequest(new ApiError("Неверный текущий пароль."));

    var error = ValidatePassword(next);
    if (error is not null)
        return Results.BadRequest(new ApiError(error));

    var (hash, salt) = PasswordHasher.Hash(next);
    db.UpdatePassword(user.Id, hash, salt);
    return Results.Ok(new { ok = true });
}).RequireAuthorization();

// ------------------------------------------------------------------
// Администрирование: список/импорт/удаление пользователей
// ------------------------------------------------------------------
app.MapGet("/api/users", (HttpContext context, ServerDatabase db) =>
{
    if (!HasAdminKey(context, adminKey))
        return Results.Json(new ApiError("Нужен корректный ключ администратора."),
            statusCode: StatusCodes.Status403Forbidden);

    return Results.Ok(db.ListUsers().Select(UserDto.From).ToList());
});

app.MapPost("/api/users/import", (HttpContext context, ImportUsersRequest request, ServerDatabase db) =>
{
    if (!HasAdminKey(context, adminKey))
        return Results.Json(new ApiError("Нужен корректный ключ администратора."),
            statusCode: StatusCodes.Status403Forbidden);

    var result = db.Import(request.Users ?? new List<ImportUserRequest>());
    return Results.Ok(result);
});

app.MapDelete("/api/users/{id:int}", (HttpContext context, int id, ServerDatabase db) =>
{
    if (!HasAdminKey(context, adminKey))
        return Results.Json(new ApiError("Нужен корректный ключ администратора."),
            statusCode: StatusCodes.Status403Forbidden);

    return db.Delete(id)
        ? Results.Ok(new { deleted = true, id })
        : Results.NotFound(new ApiError("Пользователь не найден."));
});

// ------------------------------------------------------------------
// Запуск
// ------------------------------------------------------------------
app.Logger.LogInformation("SkillUp API запущен: {Urls}", urls);
app.Logger.LogInformation("Центральная база: {DbPath}", database.DbPath);
app.Logger.LogInformation("Демо-вход: demo@example.com / demo1234");
app.Logger.LogInformation("Админ-ключ задан. Для списка пользователей используйте заголовок X-Admin-Key.");

app.Run();

// ==================================================================
// Локальные функции
// ==================================================================
static UserRecord? GetCurrentUser(ClaimsPrincipal principal, ServerDatabase db)
{
    var raw = principal.FindFirstValue(JwtRegisteredClaimNames.Sub)
              ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
    return int.TryParse(raw, out var id) ? db.GetById(id) : null;
}

static bool HasAdminKey(HttpContext context, string expected)
{
    if (!context.Request.Headers.TryGetValue("X-Admin-Key", out var values))
        return false;

    var provided = values.ToString();
    if (provided.Length == 0)
        return false;

    var a = Encoding.UTF8.GetBytes(provided);
    var b = Encoding.UTF8.GetBytes(expected);
    return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
}

static string? ValidateName(string name)
{
    if (name.Length is < 1 or > 80)
        return "Имя должно быть от 1 до 80 символов.";
    return null;
}

static string? ValidateEmail(string email)
{
    if (email.Length is < 5 or > 160)
        return "Введите корректный email.";
    if (email.Any(char.IsWhiteSpace))
        return "Email не должен содержать пробелов.";

    var at = email.IndexOf('@');
    if (at <= 0 || at != email.LastIndexOf('@'))
        return "Введите корректный email.";

    var dot = email.IndexOf('.', at);
    if (dot <= at + 1 || dot >= email.Length - 1)
        return "Введите корректный email.";

    return null;
}

static string? ValidatePassword(string password)
{
    if (password.Length is < 4 or > 128)
        return "Пароль должен быть от 4 до 128 символов.";
    return null;
}

static string? ValidateRole(int role)
    => role is 0 or 1 ? null : "Роль должна быть 0 (ученик) или 1 (преподаватель).";

static string? ValidateGrade(int? grade)
    => grade is null or (>= 1 and <= 11) ? null : "Класс должен быть от 1 до 11.";

static string LoadOrCreateJwtSecret(string contentRoot, string? environmentSecret)
{
    if (!string.IsNullOrWhiteSpace(environmentSecret) && environmentSecret.Length >= 32)
        return environmentSecret;

    var dataFolder = Path.Combine(contentRoot, "Data");
    var secretPath = Path.Combine(dataFolder, "jwt-secret.txt");

    try
    {
        if (File.Exists(secretPath))
        {
            var existing = File.ReadAllText(secretPath).Trim();
            if (existing.Length >= 32)
                return existing;
        }

        Directory.CreateDirectory(dataFolder);
        var generated = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        File.WriteAllText(secretPath, generated);
        return generated;
    }
    catch
    {
        // Если нет прав на запись — используем секрет процесса.
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    }
}

public partial class Program { }
