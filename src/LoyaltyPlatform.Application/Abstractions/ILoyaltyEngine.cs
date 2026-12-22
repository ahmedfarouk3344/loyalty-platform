using LoyaltyPlatform.Application.Models;

namespace LoyaltyPlatform.Application.Abstractions;

/// <summary>
/// The loyalty engine. Every method commits one immutable ledger entry plus the balance update
/// inside a single database transaction, and queues wallet synchronisation as an outbox row in
/// that same transaction. Nothing here calls a wallet provider.
/// </summary>
public interface ILoyaltyEngine
{
    Task<LoyaltyOperationResult> EarnAsync(LoyaltyOperationRequest request, CancellationToken cancellationToken);

    Task<LoyaltyOperationResult> RedeemAsync(LoyaltyOperationRequest request, CancellationToken cancellationToken);

    Task<LoyaltyOperationResult> ReverseAsync(Guid transactionId, string reason, string? idempotencyKey, CancellationToken cancellationToken);

    Task<ScannerCardView> GetCardAsync(string cardNumber, CancellationToken cancellationToken);

    /// <summary>Expires points that have lapsed. Returns the number of cards touched.</summary>
    Task<int> ExpireDuePointsAsync(Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken);
}

public interface IWalletSyncOutbox
{
    Task EnqueueAsync(Guid customerCardId, CancellationToken cancellationToken);
}

public interface IAuditLogger
{
    Task LogAsync(string action, string entityType, string? entityId, string? beforeJson, string? afterJson, CancellationToken cancellationToken);
}
