using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LoyaltyPlatform.Infrastructure.Persistence;

/// <summary>
/// Used only by `dotnet ef`. Production migrations target PostgreSQL; the test suite swaps the
/// provider for SQLite in <c>TestDbContextFactory</c>.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("LOYALTY_DB_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=loyalty;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .Options;

        return new AppDbContext(options);
    }
}
