using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using SupportDesk.Api.DTOs;

namespace SupportDesk.Api.Tests;

/// <summary>A signed-in person with their own HTTP client.</summary>
public sealed class TestUser
{
    public const string Password = "Test-password-123";

    private readonly ApiFactory _factory;

    private TestUser(ApiFactory factory, AuthResponse session)
    {
        _factory = factory;
        Session = session;
        Http = factory.CreateClient();
        Use(session);
    }

    public AuthResponse Session { get; private set; }
    public HttpClient Http { get; }
    public int Id => Session.User.Id;

    public void Use(AuthResponse session)
    {
        Session = session;
        Http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    public static async Task<TestUser> CreateWorkspaceAsync(ApiFactory factory, string name)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            fullName = $"{name} Admin",
            email = NewEmail(),
            password = Password,
            workspaceName = name
        });
        return await FromAsync(factory, response);
    }

    public async Task<TestUser> AddCustomerAsync(string name = "Customer")
    {
        var workspace = await Http.GetFromJsonAsync<WorkspaceResponse>("/api/workspace");
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            fullName = name,
            email = NewEmail(),
            password = Password,
            joinCode = workspace!.JoinCode
        });
        return await FromAsync(_factory, response);
    }

    public async Task<TestUser> AddAgentAsync(string name = "Agent")
    {
        var person = await AddCustomerAsync(name);
        var response = await Http.PatchAsJsonAsync(
            $"/api/workspace/members/{person.Id}/role", new { role = "Agent" });
        response.EnsureSuccessStatusCode();
        await person.RefreshAsync();
        return person;
    }

    public async Task RefreshAsync()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = Session.RefreshToken });
        response.EnsureSuccessStatusCode();
        Use((await response.Content.ReadFromJsonAsync<AuthResponse>())!);
    }

    public async Task<TicketResponse> CreateTicketAsync(
        string title = "Printer is offline", string description = "It stopped this morning.")
    {
        var response = await Http.PostAsJsonAsync(
            "/api/tickets", new { title, description, priority = "High" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TicketResponse>())!;
    }

    public Task<HttpResponseMessage> ReplyAsync(int ticketId, string body, bool internalNote = false) =>
        Http.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/messages", new { body, isInternalNote = internalNote });

    public async Task<HubConnection> ConnectAsync()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "hubs/tickets"), options =>
            {
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult<string?>(Session.AccessToken);
            })
            .Build();
        await connection.StartAsync();
        return connection;
    }

    private static async Task<TestUser> FromAsync(ApiFactory factory, HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return new TestUser(factory, (await response.Content.ReadFromJsonAsync<AuthResponse>())!);
    }
}
