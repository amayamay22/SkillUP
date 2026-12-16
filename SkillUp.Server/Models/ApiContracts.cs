namespace SkillUp.Server.Models;

// ============================ Запросы ============================

public sealed record RegisterRequest(
    string? Name,
    string? Email,
    string? Password,
    int Role = 0,
    int? Grade = null);

public sealed record LoginRequest(string? Email, string? Password);

public sealed record UpdateProfileRequest(string? Name, int? Grade);

public sealed record UpdateAvatarRequest(string? AvatarKey);

public sealed record ChangeEmailRequest(string? Email);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

/// <summary>Импорт уже существующего локального пользователя (миграция/синхронизация).</summary>
public sealed record ImportUserRequest(
    string? Name,
    string? Email,
    string? PasswordHash,
    string? PasswordSalt,
    int Role = 0,
    int? Grade = null,
    string? AvatarKey = null,
    string? CreatedAt = null);

public sealed record ImportUsersRequest(List<ImportUserRequest>? Users);

// ============================ Ответы ============================

public sealed record UserDto(
    int Id,
    string Name,
    string Email,
    int Role,
    int? Grade,
    string AvatarKey,
    string CreatedAt)
{
    public static UserDto From(UserRecord user) => new(
        user.Id,
        user.Name,
        user.Email,
        user.Role,
        user.Grade,
        user.AvatarKey,
        user.CreatedAt.ToUniversalTime().ToString("O"));
}

public sealed record AuthResponse(string Token, UserDto User);

public sealed record ImportResult(int Imported, int Skipped, int Total);

public sealed record ApiError(string Error);
