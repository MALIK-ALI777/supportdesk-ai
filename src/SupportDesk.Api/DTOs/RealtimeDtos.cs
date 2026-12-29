namespace SupportDesk.Api.DTOs;

// Sent to other viewers of a ticket while someone is typing a reply.
// IsInternalNote typing is only ever sent to the staff group for the
// ticket, so customers cannot tell that an internal note is being
// written.
public record TypingNotification(
    int TicketId,
    int UserId,
    string UserName,
    bool IsTyping,
    bool IsInternalNote);
