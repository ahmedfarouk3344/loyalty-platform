using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Domain.Entities;

public class Campaign : TenantEntity
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;

    public DateTimeOffset? StartsAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    /// <summary>Audience definition (segment rules) as JSON.</summary>
    public string AudienceJson { get; set; } = "{}";

    public string MessageTemplate { get; set; } = string.Empty;
}

public class Notification : TenantEntity
{
    public Guid? CustomerId { get; set; }

    public Guid? UserId { get; set; }

    public NotificationChannel Channel { get; set; } = NotificationChannel.InApp;

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public NotificationStatus Status { get; set; } = NotificationStatus.Queued;

    public DateTimeOffset? SentAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }

    public string? PayloadJson { get; set; }
}

public class AuditLog : TenantEntity
{
    public Guid? ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string EntityType { get; set; } = string.Empty;

    public string? EntityId { get; set; }

    public string? BeforeJson { get; set; }

    public string? AfterJson { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>An inbound provider callback. Deduplicated by provider + external id.</summary>
public class WebhookEvent : TenantEntity
{
    public string Provider { get; set; } = string.Empty;

    public string EventType { get; set; } = string.Empty;

    public string ExternalId { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = "{}";

    public WebhookEventStatus Status { get; set; } = WebhookEventStatus.Received;

    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ProcessedAt { get; set; }

    public string? Error { get; set; }
}

/// <summary>
/// The record that makes a mutation safe to retry. Unique on (TenantId, Key). A replay with the
/// same key and the same request hash returns the stored response; a different hash is a conflict.
/// </summary>
public class IdempotencyRecord : TenantEntity
{
    public string Key { get; set; } = string.Empty;

    public string RequestHash { get; set; } = string.Empty;

    public string Endpoint { get; set; } = string.Empty;

    public int StatusCode { get; set; }

    public string? ResponseJson { get; set; }

    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.AddHours(24);
}
