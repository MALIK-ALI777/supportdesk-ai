using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SupportDesk.Api.Data;
using SupportDesk.Api.DTOs;
using SupportDesk.Api.Services;

namespace SupportDesk.Api.Controllers;

/// <summary>
/// Proxy to the Python/Flask RAG assistant (ai-service/). Requires the
/// same JWT as every other endpoint; the Flask service itself is not
/// exposed to browsers, and the optional shared secret never leaves
/// the server. If the assistant is down the caller gets a clear 502
/// instead of a hung request or a fabricated answer.
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class AssistantController : ControllerBase
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AssistantOptions _options;

    public AssistantController(
        IHttpClientFactory httpClientFactory,
        IOptions<AssistantOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    [HttpPost("ask")]
    public async Task<IActionResult> Ask(
        AskAssistantRequest request,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("Assistant");
        using var message = new HttpRequestMessage(
            HttpMethod.Post, "/api/assistant/ask")
        {
            Content = JsonContent.Create(new
            {
                question = request.Question.Trim(),
                top_k = Math.Clamp(request.TopK, 1, 5),
                // Taken from the token, so stored history is per workspace.
                tenant_id = User.GetTenantId(),
                user_id = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)
            })
        };
        if (!string.IsNullOrWhiteSpace(_options.SharedSecret))
            message.Headers.Add("X-Assistant-Secret", _options.SharedSecret);

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(message, cancellationToken);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or TaskCanceledException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                message = "The assistant service is unavailable. " +
                          "Is ai-service running on " + _options.BaseUrl + "?"
            });
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return new ContentResult
        {
            Content = body,
            ContentType = "application/json",
            StatusCode = (int)response.StatusCode
        };
    }
}
