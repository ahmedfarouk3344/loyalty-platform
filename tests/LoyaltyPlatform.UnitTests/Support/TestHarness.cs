using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Services;

namespace LoyaltyPlatform.UnitTests.Support;

public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
}

public sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public Guid TenantId { get; set; }

    public string? Email { get; set; } = "staff@example.com";

    public bool IsAuthenticated { get; set; } = true;

    public IReadOnlyCollection<string> Roles { get; set; } = Array.Empty<string>();

    public IReadOnlyCollection<string> Permissions { get; set; } = Array.Empty<string>();

    public Guid? EmployeeId { get; set; }

    public Guid? BranchId { get; set; }

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

/// <summary>
/// A SQLite database that lives for the duration of one test. SQLite is used instead of PostgreSQL
/// because no PostgreSQL server is available in this environment; every behaviour under test
/// (transactions, unique indexes, optimistic concurrency) is relational and provider neutral.
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    public TestDatabase(Guid tenantId, IExecutionStrategy? executionStrategy = null)
    {
        TenantId = tenantId;
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        TenantContext = new TenantContext();
        TenantContext.Resolve(tenantId, "test");
        Clock = new FakeClock();
        User = new FakeCurrentUser { TenantId = tenantId };

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection, relational =>
            {
                if (executionStrategy is not null)
                {
                    // Mirrors what Npgsql registers in production: a strategy that reports retries.
                    relational.ExecutionStrategy(_ => executionStrategy);
                }
            })
            .EnableSensitiveDataLogging()
            .Options;

        Context = new AppDbContext(options, TenantContext, Clock);
        Context.Database.EnsureCreated();
    }

    public Guid TenantId { get; }

    public TenantContext TenantContext { get; }

    public FakeClock Clock { get; }

    public FakeCurrentUser User { get; }

    public AppDbContext Context { get; }

    public AppDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        return new AppDbContext(options, TenantContext, Clock);
    }

    public LoyaltyEngine CreateEngine(AppDbContext? context = null)
    {
        var db = context ?? Context;
        return new LoyaltyEngine(
            db,
            TenantContext,
            User,
            Clock,
            new WalletSyncOutbox(db, TenantContext),
            NullLogger<LoyaltyEngine>.Instance);
    }

    /// <summary>Creates a tenant, a stamp program with its rules, a customer and a card.</summary>
    public async Task<(Customer Customer, CustomerCard Card, LoyaltyProgram Program)> SeedCardAsync(
        int stampGoal = 10,
        int maxStampsPerScan = 5)
    {
        var db = Context;

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Test Coffee", Slug = "test-coffee", ContactEmail = "owner@test.example" });

        db.TenantSettings.Add(new TenantSettings
        {
            TenantId = TenantId,
            BrandName = "Test Coffee",
            MaxStampsPerScan = maxStampsPerScan,
            MaxPointsPerScan = 500
        });

        var program = new LoyaltyProgram
        {
            TenantId = TenantId,
            Name = "Stamp card",
            Type = Domain.Enums.LoyaltyProgramType.Stamp,
            Status = Domain.Enums.LoyaltyProgramStatus.Active,
            IsDefault = true,
            StampGoal = stampGoal
        };

        db.LoyaltyPrograms.Add(program);

        db.LoyaltyRules.Add(new LoyaltyRule
        {
            TenantId = TenantId,
            LoyaltyProgramId = program.Id,
            Code = "earn",
            Name = "One stamp per scan",
            Kind = Domain.Enums.LoyaltyRuleKind.EarnPerScan,
            StampsPerScan = 1,
            IsActive = true
        });

        var customer = new Customer
        {
            TenantId = TenantId,
            FullName = "Mona Hassan",
            Phone = "+201000000001"
        };

        db.Customers.Add(customer);

        var card = new CustomerCard
        {
            TenantId = TenantId,
            CustomerId = customer.Id,
            LoyaltyProgramId = program.Id,
            CardNumber = "CARD000001",
            Status = Domain.Enums.CustomerCardStatus.Active
        };

        db.CustomerCards.Add(card);

        db.LoyaltyLedgers.Add(new LoyaltyLedger
        {
            TenantId = TenantId,
            CustomerCardId = card.Id
        });

        await db.SaveChangesAsync();
        return (customer, card, program);
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await _connection.DisposeAsync();
    }
}

/// <summary>
/// Stands in for NpgsqlRetryingExecutionStrategy and counts how often the engine runs work through
/// it. Npgsql refuses a user-initiated transaction started outside the strategy, which is exactly
/// how every stamp call failed in production while the SQLite tests stayed green.
/// </summary>
public sealed class SpyRetryingExecutionStrategy : IExecutionStrategy
{
    public int Executions { get; private set; }

    public bool RetriesOnFailure => true;

    public TResult Execute<TState, TResult>(
        TState state,
        Func<DbContext, TState, TResult> operation,
        Func<DbContext, TState, ExecutionResult<TResult>>? verifySucceeded)
    {
        Executions++;
        return operation(null!, state);
    }

    public Task<TResult> ExecuteAsync<TState, TResult>(
        TState state,
        Func<DbContext, TState, CancellationToken, Task<TResult>> operation,
        Func<DbContext, TState, CancellationToken, Task<ExecutionResult<TResult>>>? verifySucceeded,
        CancellationToken cancellationToken = default)
    {
        Executions++;
        return operation(null!, state, cancellationToken);
    }
}
