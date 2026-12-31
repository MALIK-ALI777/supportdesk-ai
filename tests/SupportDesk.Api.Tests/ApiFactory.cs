using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SupportDesk.Api.Data;

namespace SupportDesk.Api.Tests;

/// <summary>
/// Starts the real API in memory with its own empty database.
///
/// By default that is a throwaway SQLite file, so "dotnet test" works on any
/// machine. Set TEST_SQLSERVER to a connection string (without a database
/// name) to run the same tests on SQL Server using the real migrations.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly string? SqlServer = Environment.GetEnvironmentVariable("TEST_SQLSERVER");

    // A file, not ":memory:", so requests running at once each get their
    // own connection.
    private readonly string _sqliteFile =
        Path.Combine(Path.GetTempPath(), $"supportdesk_test_{Guid.NewGuid():N}.db");
    private readonly string _databaseName = $"supportdesk_test_{Guid.NewGuid():N}";

    public int AuthPermitPerMinute { get; init; } = 10_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", "test-only-signing-key-0123456789-abcdefghij");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", AuthPermitPerMinute.ToString());
        // Nothing listens here, which is what the "assistant is down" test needs.
        builder.UseSetting("Assistant:BaseUrl", "http://127.0.0.1:1");

        builder.ConfigureLogging(logging => logging.AddProvider(new ErrorLog()));

        builder.ConfigureTestServices(services =>
        {
            var existing = services.Single(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            services.Remove(existing);
            services.AddDbContext<AppDbContext>(options =>
            {
                if (string.IsNullOrEmpty(SqlServer))
                    options.UseSqlite($"Data Source={_sqliteFile}");
                else
                    options.UseSqlServer($"{SqlServer};Database={_databaseName}");
            });
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (db.Database.IsSqlite())
            await db.Database.EnsureCreatedAsync();
        else
            await db.Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (db.Database.IsSqlServer())
                await db.Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_sqliteFile);
    }
}
