using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Application.Services;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Infrastructure.Identity;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Services;
using LoyaltyPlatform.Infrastructure.Wallet;

namespace LoyaltyPlatform.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence, identity, the loyalty engine and the wallet services.
    ///
    /// Provider: PostgreSQL (Npgsql) in production. The integration tests replace this registration
    /// with SQLite, because there is no PostgreSQL server in the build environment. Everything the
    /// application relies on (transactions, unique indexes, concurrency tokens) is provider-neutral.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration["Database:Provider"] ?? "Postgres";
        // Hosted providers hand out a URI; Npgsql only reads the keyword form.
        var connectionString = PostgresConnectionString.Normalize(configuration.GetConnectionString("Default"));

        services.AddDbContext<AppDbContext>(options =>
        {
            if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlite(connectionString ?? "Data Source=loyalty.db");
            }
            else
            {
                options.UseNpgsql(connectionString, npgsql =>
                {
                    npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                    npgsql.EnableRetryOnFailure(3);
                });
            }
        });

        services.AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 10;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.User.RequireUniqueEmail = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<Role>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName));
        services.AddOptions<QrOptions>().Bind(configuration.GetSection(QrOptions.SectionName));
        services.AddOptions<GoogleWalletOptions>().Bind(configuration.GetSection(GoogleWalletOptions.SectionName));
        services.AddOptions<AppleWalletOptions>().Bind(configuration.GetSection(AppleWalletOptions.SectionName));

        services.AddHttpContextAccessor();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IQrTokenService, QrTokenService>();

        services.AddScoped<IWalletSyncOutbox, WalletSyncOutbox>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<ILoyaltyEngine, LoyaltyEngine>();

        services.AddSingleton<IGoogleWalletService, GoogleWalletService>();
        services.AddSingleton<IAppleWalletService, AppleWalletService>();
        services.AddHttpClient("google-wallet");

        services.AddHostedService<WalletSyncBackgroundService>();
        services.AddHostedService<PointsExpiryBackgroundService>();

        return services;
    }
}
