using System.ComponentModel.DataAnnotations;
using SupportDesk.Api.Models;

namespace SupportDesk.Api.DTOs;

// CustomerId is only honoured when staff (Agent/Admin) create a ticket on
// behalf of a customer; a customer always creates tickets for themselves.
public record CreateTicketRequest(
    [Required, MaxLength(200)] string Title,
    [Required, MaxLength(4000)] string Description,
    TicketPriority Priority = TicketPriority.Medium,
    [MaxLength(80)] string? Category = null,
    int? CustomerId = null);

// Partial update: null fields are left unchanged.
public record UpdateTicketRequest(
    [MaxLength(200)] string? Title = null,
    [MaxLength(4000)] string? Description = null,
    TicketPriority? Priority = null,
    [MaxLength(80)] string? Category = null);

public record UpdateTicketStatusRequest([Required] TicketStatus Status);

// AgentId null unassigns the ticket.
public record AssignTicketRequest(int? AgentId);

public record CreateTicketMessageRequest(
    [Required, MaxLength(4000)] string Body,
    bool IsInternalNote = false);

public record TicketMessageResponse(
    int Id,
    int TicketId,
    int SenderId,
    string SenderName,
    string SenderRole,
    string Body,
    bool IsInternalNote,
    DateTime CreatedAtUtc);

public record TicketResponse(
    int Id,
    string Title,
    string Description,
    string? Category,
    string Status,
    string Priority,
    int CustomerId,
    string CustomerName,
    string CustomerEmail,
    int? AssignedAgentId,
    string? AssignedAgentName,
    int MessageCount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? ResolvedAtUtc);

public record TicketDetailResponse(
    TicketResponse Ticket,
    IReadOnlyList<TicketMessageResponse> Messages);

// Role-scoped counts for the dashboard: customers see counts for their own
// tickets only, staff see counts across all tickets.
public record TicketStatsResponse(
    int Total,
    int Open,
    int InProgress,
    int WaitingOnCustomer,
    int Resolved,
    int Closed,
    int Unassigned,
    int AssignedToMe);
