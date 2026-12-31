using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using SupportDesk.Api.DTOs;

namespace SupportDesk.Api.Tests;

public class WorkspaceTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public WorkspaceTests(ApiFactory factory) => _factory = factory;

    private Task<TestUser> NewWorkspace() => TestUser.CreateWorkspaceAsync(_factory, "Acme");

    private static Task<HttpResponseMessage> SetRole(TestUser by, TestUser person, string role) =>
        by.Http.PatchAsJsonAsync($"/api/workspace/members/{person.Id}/role", new { role });

    [Fact]
    public async Task A_role_change_takes_effect_at_once()
    {
        var admin = await NewWorkspace();
        var person = await admin.AddCustomerAsync();

        await SetRole(admin, person, "Agent");
        var withOldToken = await person.Http.GetAsync("/api/tickets");
        await person.RefreshAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, withOldToken.StatusCode);
        Assert.Equal("Agent", person.Session.User.Role);
    }

    [Fact]
    public async Task Demoting_an_agent_unassigns_them_and_drops_their_live_connection()
    {
        var admin = await NewWorkspace();
        var agent = await admin.AddAgentAsync();
        var ticket = await admin.CreateTicketAsync();
        await admin.Http.PatchAsJsonAsync($"/api/tickets/{ticket.Id}/assign", new { agentId = agent.Id });
        await using var connection = await agent.ConnectAsync();
        var closed = new TaskCompletionSource();
        connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };

        await SetRole(admin, agent, "Customer");

        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var after = await admin.Http.GetFromJsonAsync<TicketDetailResponse>($"/api/tickets/{ticket.Id}");
        Assert.Null(after!.Ticket.AssignedAgentId);
    }

    [Fact]
    public async Task Only_admins_manage_the_workspace()
    {
        var admin = await NewWorkspace();
        var agent = await admin.AddAgentAsync();

        var seenByAgent = await agent.Http.GetFromJsonAsync<WorkspaceResponse>("/api/workspace");
        var promoteSelf = await SetRole(agent, agent, "Admin");
        var replaceCode = await agent.Http.PostAsync("/api/workspace/join-code", null);
        var demoteSelf = await SetRole(admin, admin, "Customer");

        Assert.Null(seenByAgent!.JoinCode);
        Assert.Equal(HttpStatusCode.Forbidden, promoteSelf.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, replaceCode.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, demoteSelf.StatusCode);
    }

    [Fact]
    public async Task A_replaced_invite_code_stops_working()
    {
        var admin = await NewWorkspace();
        var before = await admin.Http.GetFromJsonAsync<WorkspaceResponse>("/api/workspace");

        var response = await admin.Http.PostAsync("/api/workspace/join-code", null);
        var after = await response.Content.ReadFromJsonAsync<WorkspaceResponse>();
        var oldCode = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Late",
            email = "late@example.test",
            password = TestUser.Password,
            joinCode = before!.JoinCode
        });

        Assert.NotEqual(before.JoinCode, after!.JoinCode);
        Assert.Equal(HttpStatusCode.BadRequest, oldCode.StatusCode);
    }

    [Fact]
    public async Task Internal_notes_are_not_pushed_to_the_customer()
    {
        var admin = await NewWorkspace();
        var customer = await admin.AddCustomerAsync();
        var ticket = await customer.CreateTicketAsync();
        await using var staffSide = await admin.ConnectAsync();
        await using var customerSide = await customer.ConnectAsync();
        await staffSide.InvokeAsync("JoinTicket", ticket.Id);
        await customerSide.InvokeAsync("JoinTicket", ticket.Id);
        var publicReply = new TaskCompletionSource();
        var seenByCustomer = new List<string>();
        customerSide.On<TicketMessageResponse>("ReceiveMessage", message =>
        {
            seenByCustomer.Add(message.Body);
            if (message.Body == "public")
                publicReply.TrySetResult();
        });

        await admin.ReplyAsync(ticket.Id, "private", internalNote: true);
        await admin.ReplyAsync(ticket.Id, "public");

        await publicReply.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(300);
        Assert.Equal(new[] { "public" }, seenByCustomer);
    }
}
