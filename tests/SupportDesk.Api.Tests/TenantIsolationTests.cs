using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using SupportDesk.Api.DTOs;

namespace SupportDesk.Api.Tests;

/// <summary>
/// Two companies share one system. Even the other company's admin must get
/// nothing: not through the REST API and not over the live connection.
/// </summary>
public class TenantIsolationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public TenantIsolationTests(ApiFactory factory) => _factory = factory;

    private async Task<(TestUser Acme, TestUser Other, TicketResponse Ticket)> TwoWorkspacesAsync()
    {
        var acme = await TestUser.CreateWorkspaceAsync(_factory, "Acme");
        var other = await TestUser.CreateWorkspaceAsync(_factory, "Other Co");
        var ticket = await acme.CreateTicketAsync("Secret Acme problem");
        return (acme, other, ticket);
    }

    [Fact]
    public async Task Another_workspace_cannot_read_or_change_a_ticket()
    {
        var (acme, other, ticket) = await TwoWorkspacesAsync();
        var url = $"/api/tickets/{ticket.Id}";

        var responses = new[]
        {
            await other.Http.GetAsync(url),
            await other.Http.GetAsync($"{url}/messages"),
            await other.Http.PutAsJsonAsync(url, new { title = "Changed" }),
            await other.Http.PatchAsJsonAsync($"{url}/status", new { status = "Closed" }),
            await other.Http.PatchAsJsonAsync($"{url}/assign", new { agentId = other.Id }),
            await other.ReplyAsync(ticket.Id, "Hello from outside"),
            await other.Http.DeleteAsync(url)
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        var untouched = await acme.Http.GetFromJsonAsync<TicketDetailResponse>(url);
        Assert.Equal("Secret Acme problem", untouched!.Ticket.Title);
        Assert.Equal("Open", untouched.Ticket.Status);
        Assert.Empty(untouched.Messages);
    }

    [Fact]
    public async Task Lists_search_and_counts_stay_inside_the_workspace()
    {
        var (_, other, _) = await TwoWorkspacesAsync();

        var list = await other.Http.GetFromJsonAsync<List<TicketResponse>>("/api/tickets");
        var found = await other.Http.GetFromJsonAsync<List<TicketResponse>>("/api/tickets?search=Secret");
        var stats = await other.Http.GetFromJsonAsync<TicketStatsResponse>("/api/tickets/stats");
        var members = await other.Http.GetFromJsonAsync<List<MemberResponse>>("/api/workspace/members");

        Assert.Empty(list!);
        Assert.Empty(found!);
        Assert.Equal(0, stats!.Total);
        Assert.Single(members!);
    }

    [Fact]
    public async Task People_cannot_be_borrowed_from_another_workspace()
    {
        var (acme, other, ticket) = await TwoWorkspacesAsync();
        var outsider = await other.AddCustomerAsync("Outside customer");

        var assign = await acme.Http.PatchAsJsonAsync(
            $"/api/tickets/{ticket.Id}/assign", new { agentId = other.Id });
        var onBehalf = await acme.Http.PostAsJsonAsync(
            "/api/tickets", new { title = "For them", description = "x", customerId = outsider.Id });
        var promote = await acme.Http.PatchAsJsonAsync(
            $"/api/workspace/members/{outsider.Id}/role", new { role = "Agent" });

        Assert.Equal(HttpStatusCode.BadRequest, assign.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, onBehalf.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, promote.StatusCode);
    }

    [Fact]
    public async Task Live_updates_never_cross_workspaces()
    {
        var (acme, other, ticket) = await TwoWorkspacesAsync();
        await using var mine = await acme.ConnectAsync();
        await using var theirs = await other.ConnectAsync();
        var received = new TaskCompletionSource<TicketResponse>();
        var leaked = new List<string>();
        mine.On<TicketResponse>("TicketUpdated", t => received.TrySetResult(t));
        theirs.On<TicketResponse>("TicketUpdated", _ => leaked.Add("updated"));
        theirs.On<TicketResponse>("TicketCreated", _ => leaked.Add("created"));
        theirs.On<TicketMessageResponse>("ReceiveMessage", _ => leaked.Add("message"));

        await Assert.ThrowsAsync<HubException>(() => theirs.InvokeAsync("JoinTicket", ticket.Id));
        await acme.CreateTicketAsync("Second ticket");
        await acme.ReplyAsync(ticket.Id, "Working on it");
        await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(500);

        Assert.Empty(leaked);
    }
}
