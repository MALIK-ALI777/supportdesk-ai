using System.Net;
using System.Net.Http.Json;
using SupportDesk.Api.DTOs;

namespace SupportDesk.Api.Tests;

public class TicketRulesTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public TicketRulesTests(ApiFactory factory) => _factory = factory;

    private Task<TestUser> NewWorkspace() => TestUser.CreateWorkspaceAsync(_factory, "Acme");

    private static async Task<TicketDetailResponse> Read(TestUser user, int ticketId) =>
        (await user.Http.GetFromJsonAsync<TicketDetailResponse>($"/api/tickets/{ticketId}"))!;

    [Fact]
    public async Task A_customer_only_sees_their_own_tickets()
    {
        var admin = await NewWorkspace();
        var ayesha = await admin.AddCustomerAsync("Ayesha");
        var bilal = await admin.AddCustomerAsync("Bilal");
        var ticket = await ayesha.CreateTicketAsync();

        var list = await bilal.Http.GetFromJsonAsync<List<TicketResponse>>("/api/tickets");
        var direct = await bilal.Http.GetAsync($"/api/tickets/{ticket.Id}");

        Assert.Empty(list!);
        Assert.Equal(HttpStatusCode.NotFound, direct.StatusCode);
    }

    [Fact]
    public async Task Internal_notes_are_hidden_from_the_customer()
    {
        var admin = await NewWorkspace();
        var customer = await admin.AddCustomerAsync();
        var ticket = await customer.CreateTicketAsync();
        await admin.ReplyAsync(ticket.Id, "Staff only", internalNote: true);

        var forStaff = await Read(admin, ticket.Id);
        var forCustomer = await Read(customer, ticket.Id);
        var attempt = await customer.ReplyAsync(ticket.Id, "My note", internalNote: true);

        Assert.Single(forStaff.Messages);
        Assert.Empty(forCustomer.Messages);
        Assert.Equal(0, forCustomer.Ticket.MessageCount);
        Assert.Equal(HttpStatusCode.Forbidden, attempt.StatusCode);
    }

    [Fact]
    public async Task The_status_shows_whose_turn_it_is()
    {
        var admin = await NewWorkspace();
        var customer = await admin.AddCustomerAsync();
        var agent = await admin.AddAgentAsync();
        var ticket = await customer.CreateTicketAsync();

        await agent.ReplyAsync(ticket.Id, "Which printer?");
        var afterAgent = (await Read(agent, ticket.Id)).Ticket.Status;
        await customer.ReplyAsync(ticket.Id, "The one upstairs.");
        var afterCustomer = (await Read(agent, ticket.Id)).Ticket.Status;

        Assert.Equal("WaitingOnCustomer", afterAgent);
        Assert.Equal("InProgress", afterCustomer);
    }

    [Fact]
    public async Task Staff_actions_are_closed_to_customers()
    {
        var admin = await NewWorkspace();
        var customer = await admin.AddCustomerAsync();
        var agent = await admin.AddAgentAsync();
        var ticket = await customer.CreateTicketAsync();
        var url = $"/api/tickets/{ticket.Id}";

        var resolve = await customer.Http.PatchAsJsonAsync($"{url}/status", new { status = "Resolved" });
        var assign = await customer.Http.PatchAsJsonAsync($"{url}/assign", new { agentId = agent.Id });
        var members = await customer.Http.GetAsync("/api/workspace/members");
        var agentDelete = await agent.Http.DeleteAsync(url);
        var adminDelete = await admin.Http.DeleteAsync(url);

        Assert.Equal(HttpStatusCode.Forbidden, resolve.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, assign.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, members.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, agentDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, adminDelete.StatusCode);
    }

    [Fact]
    public async Task A_closed_ticket_takes_no_more_messages()
    {
        var admin = await NewWorkspace();
        var ticket = await admin.CreateTicketAsync();
        await admin.Http.PatchAsJsonAsync($"/api/tickets/{ticket.Id}/status", new { status = "Closed" });

        var response = await admin.ReplyAsync(ticket.Id, "Too late");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("PRINTER", 1)]
    [InlineData("50%", 1)]
    [InlineData("5_%", 0)]
    public async Task Search_ignores_case_and_treats_wildcards_as_text(string term, int expected)
    {
        var admin = await NewWorkspace();
        await admin.CreateTicketAsync("Printer toner at 50%", "Replace soon.");
        await admin.CreateTicketAsync("Monitor flickers", "Since 500 lines of logs.");

        var found = await admin.Http.GetFromJsonAsync<List<TicketResponse>>(
            $"/api/tickets?search={Uri.EscapeDataString(term)}");

        Assert.Equal(expected, found!.Count);
    }

    [Fact]
    public async Task Dates_are_sent_as_utc()
    {
        var admin = await NewWorkspace();
        var ticket = await admin.CreateTicketAsync();

        var json = await admin.Http.GetStringAsync($"/api/tickets/{ticket.Id}");

        Assert.Matches("\"createdAtUtc\":\"[^\"]+Z\"", json);
    }

    [Fact]
    public async Task The_assistant_needs_a_login_and_fails_clearly_when_down()
    {
        var admin = await NewWorkspace();
        var body = new { question = "How do statuses work?" };

        var anonymous = await _factory.CreateClient().PostAsJsonAsync("/api/assistant/ask", body);
        var signedIn = await admin.Http.PostAsJsonAsync("/api/assistant/ask", body);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, signedIn.StatusCode);
    }
}
