using System.ComponentModel.DataAnnotations;
using SupportDesk.Api.Models;

namespace SupportDesk.Api.DTOs;

// JoinCode is only filled in for admins.
public record WorkspaceResponse(int Id, string Name, string? JoinCode, int MemberCount);

public record MemberResponse(int Id, string FullName, string Email, string Role, DateTime CreatedAtUtc);

public record ChangeRoleRequest([Required] UserRole Role);
