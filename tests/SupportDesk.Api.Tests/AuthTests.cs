using System.Net;
using System.Net.Http.Json;
using SupportDesk.Api.DTOs;

namespace SupportDesk.Api.Tests;

public class AuthTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AuthTests(ApiFactory factory) => _factory = factory;

    private Task<HttpResponseMessage> Register(object body) =>
        _factory.CreateClient().PostAsJsonAsync("/api/auth/register", body);

    [Fact]
    public async Task Creating_a_workspace_makes_its_admin()
    {
        var admin = await TestUser.CreateWorkspaceAsync(_factory, "Acme");

        Assert.Equal("Admin", admin.Session.User.Role);
        Assert.Equal("Acme", admin.Session.User.WorkspaceName);
    }

    [Fact]
    public async Task Joining_makes_a_customer_even_if_a_role_is_sent()
    {
        var admin = await TestUser.CreateWorkspaceAsync(_factory, "Acme");
        var workspace = await admin.Http.GetFromJsonAsync<WorkspaceResponse>("/api/workspace");

        var response = await Register(new
        {
            fullName = "Sneaky",
            email = "sneaky@example.test",
            password = TestUser.Password,
            joinCode = workspace!.JoinCode!.ToLowerInvariant(),
            role = "Admin"
        });

        var session = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.Equal("Customer", session!.User.Role);
        Assert.Equal(admin.Session.User.TenantId, session.User.TenantId);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Acme", "ABCDEFGHJK")]
    [InlineData(null, "NOTACODE22")]
    public async Task Registration_needs_exactly_one_valid_way_in(string? workspaceName, string? joinCode)
    {
        var response = await Register(new
        {
            fullName = "Nobody",
            email = $"{Guid.NewGuid():N}@example.test",
            password = TestUser.Password,
            workspaceName,
            joinCode
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", "long-enough-password")]
    [InlineData("ok@example.test", "short")]
    public async Task Invalid_input_is_rejected(string email, string password)
    {
        var response = await Register(new
        {
            fullName = "Nobody",
            email,
            password,
            workspaceName = "Acme"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_email_can_only_be_used_once_across_workspaces()
    {
        var admin = await TestUser.CreateWorkspaceAsync(_factory, "Acme");

        var response = await Register(new
        {
            fullName = "Copy",
            email = admin.Session.User.Email.ToUpperInvariant(),
            password = TestUser.Password,
            workspaceName = "Other"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_works_and_a_wrong_password_does_not()
    {
        var admin = await TestUser.CreateWorkspaceAsync(_factory, "Acme");
        var client = _factory.CreateClient();
        var email = admin.Session.User.Email;

        var good = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password = TestUser.Password });
        var bad = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password = "wrong-password" });

        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
    }

    [Fact]
    public async Task Reusing_an_old_refresh_token_ends_every_session()
    {
        var admin = await TestUser.CreateWorkspaceAsync(_factory, "Acme");
        var first = admin.Session.RefreshToken;
        await admin.RefreshAsync();
        var second = admin.Session.RefreshToken;
        var client = _factory.CreateClient();

        var reuse = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first });
        var afterReuse = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = second });

        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var admin = await TestUser.CreateWorkspaceAsync(_factory, "Acme");
        var body = new { refreshToken = admin.Session.RefreshToken };

        await admin.Http.PostAsJsonAsync("/api/auth/logout", body);
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/refresh", body);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Repeated_attempts_are_slowed_down()
    {
        var factory = new ApiFactory { AuthPermitPerMinute = 3 };
        await factory.InitializeAsync();
        var client = factory.CreateClient();
        var body = new { email = "nobody@example.test", password = "wrong-password" };

        var codes = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 4; attempt++)
            codes.Add((await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
        await ((IAsyncLifetime)factory).DisposeAsync();
    }
}
