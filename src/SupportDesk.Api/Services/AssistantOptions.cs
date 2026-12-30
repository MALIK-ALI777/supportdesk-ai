namespace SupportDesk.Api.Services;

// Settings for the Python/Flask RAG assistant microservice (ai-service/).
// The browser never calls it directly: AssistantController proxies after
// JWT auth, so the service and its shared secret stay server-side.
public class AssistantOptions
{
    public const string SectionName = "Assistant";

    public string BaseUrl { get; set; } = "http://127.0.0.1:8000";

    // Optional. When set, it is sent as X-Assistant-Secret and must match
    // ASSISTANT_SHARED_SECRET on the Flask service. Set via user-secrets
    // or environment variable, never commit a real value.
    public string? SharedSecret { get; set; }
}
