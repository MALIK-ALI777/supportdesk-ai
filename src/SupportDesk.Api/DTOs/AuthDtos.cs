using System.ComponentModel.DataAnnotations;
namespace SupportDesk.Api.DTOs;

// Either WorkspaceName (create a new workspace and become its admin) or
// JoinCode (join an existing one as a customer). The role is decided by the
// server, never by the caller.
public record RegisterRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MinLength(8), MaxLength(100)] string Password,
    [MaxLength(100)] string? WorkspaceName = null,
    [MaxLength(20)] string? JoinCode = null);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public record RefreshRequest([Required] string RefreshToken);

public record LogoutRequest([Required] string RefreshToken);

public record UserResponse(
    int Id,
    string FullName,
    string Email,
    string Role,
    int TenantId,
    string WorkspaceName);

public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAtUtc,
    UserResponse User);
