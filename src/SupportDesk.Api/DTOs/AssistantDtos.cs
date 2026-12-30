using System.ComponentModel.DataAnnotations;

namespace SupportDesk.Api.DTOs;

// Forwarded to the Flask RAG service. The response shape (answer, mode,
// citations, history_saved) is defined by ai-service/app.py and passed
// through unchanged so the React widget has one contract to render.
public record AskAssistantRequest(
    [Required, MaxLength(1000)] string Question,
    int TopK = 3);
