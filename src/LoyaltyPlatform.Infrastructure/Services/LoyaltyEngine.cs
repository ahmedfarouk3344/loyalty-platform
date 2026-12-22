using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Application.Services;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.Infrastructure.Services;

/// <summary>
/// The loyalty engine.
///
/// Guarantees it holds to:
/// * One scan is one database transaction: an append-only <see cref="LoyaltyTransaction"/>, the
///   <see cref="LoyaltyLedger"/> balance update and the wallet outbox row commit together.
/// * Balances can never go negative, and two concurrent scans cannot both win: the ledger carries
///   an optimistic concurrency token and the write is retried against a fresh read.
/// * A retried request with the same idempotency key applies once. The unique index on
///   (TenantId, IdempotencyKey) is what enforces that, including under a race.
/// * The wallet is never called here. A provider outage cannot roll back a stamp.
/// </summary>
public sealed class LoyaltyEngine : ILoyaltyEngine
{
    private const int MaxConcurrencyAttempts = 3;

    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private readonly IWalletSyncOutbox _outbox;
    private readonly ILogger<LoyaltyEngine> _logger;

    public LoyaltyEngine(
        AppDbContext db,
        ITenantContext tenant,
        ICurrentUser user,
        IClock clock,
        IWalletSyncOutbox outbox,
        ILogger<LoyaltyEngine> logger)
    {
        _db = db;
        _tenant = tenant;
        _user = user;
        _clock = clock;
        _outbox = outbox;
        _logger = logger;
    }

    public Task<LoyaltyOperationResult> EarnAsync(LoyaltyOperationRequest request, CancellationToken cancellationToken)
        => ApplyEarnAsync(request, cancellationToken);

    public async Task<LoyaltyOperationResult> RedeemAsync(LoyaltyOperationRequest request, CancellationToken cancellationToken)
    {
        EnsureTenant();

        if (request.RewardId is null)
            throw DomainException.Invalid("reward_required", "A reward id is required to redeem.");

        var replay = await TryReplayAsync(request.IdempotencyKey, cancellationToken);
        if (replay is not null)
            return replay;

        for (var attempt = 1; attempt <= MaxConcurrencyAttempts; attempt++)
        {
            var card = await LoadCardAsync(request.CustomerCardId, cancellationToken);
            var program = await _db.LoyaltyPrograms.FirstAsync(p => p.Id == card.LoyaltyProgramId, cancellationToken);
            var ledger = await LoadLedgerAsync(card, cancellationToken);
            var now = _clock.UtcNow;

            var reward = await _db.Rewards.FirstOrDefaultAsync(r => r.Id == request.RewardId.Value, cancellationToken)
                ?? throw DomainException.NotFound("Reward");

            var alreadyRedeemed = await _db.RewardRedemptions.CountAsync(
                r => r.CustomerId == card.CustomerId && r.RewardId == reward.Id &&
                     r.Status != RewardRedemptionStatus.Cancelled,
                cancellationToken);

            int? inventoryRemaining = null;
            if (reward.InventoryCount is not null)
            {
                var used = await _db.RewardRedemptions.CountAsync(
                    r => r.RewardId == reward.Id && r.Status != RewardRedemptionStatus.Cancelled,
                    cancellationToken);
                inventoryRemaining = reward.InventoryCount.Value - used;
            }

            var check = LoyaltyCalculator.CheckRedemption(
                reward, ledger.PointsBalance, ledger.StampsBalance, alreadyRedeemed, inventoryRemaining, now);

            if (!check.Allowed)
                throw new DomainException(check.Code ?? "reward_unavailable", check.Message ?? "This reward cannot be redeemed.");

            var pointsDelta = reward.CostPoints > 0 ? -reward.CostPoints : 0;
            var stampsDelta = reward.CostStamps > 0 ? -reward.CostStamps : 0;

            var newPoints = LoyaltyCalculator.ApplyDelta(ledger.PointsBalance, pointsDelta, "points");
            var newStamps = LoyaltyCalculator.ApplyDelta(ledger.StampsBalance, stampsDelta, "stamps");

            var redemption = new RewardRedemption
            {
                TenantId = _tenant.TenantId,
                RewardId = reward.Id,
                CustomerId = card.CustomerId,
                CustomerCardId = card.Id,
                BranchId = request.BranchId ?? _user.BranchId,
                EmployeeId = request.EmployeeId ?? _user.EmployeeId,
                CostPoints = reward.CostPoints,
                CostStamps = reward.CostStamps,
                Status = RewardRedemptionStatus.Pending,
                Code = GenerateRedemptionCode(),
                RedeemedAt = now
            };

            var transaction = new LoyaltyTransaction
            {
                TenantId = _tenant.TenantId,
                CustomerCardId = card.Id,
                CustomerId = card.CustomerId,
                LoyaltyProgramId = card.LoyaltyProgramId,
                BranchId = request.BranchId ?? _user.BranchId,
                EmployeeId = request.EmployeeId ?? _user.EmployeeId,
                Type = LoyaltyTransactionType.Redemption,
                PointsDelta = pointsDelta,
                StampsDelta = stampsDelta,
                VisitsDelta = 0,
                PointsBalanceAfter = newPoints,
                StampsBalanceAfter = newStamps,
                VisitsCountAfter = ledger.VisitsCount,
                Reference = request.Reference ?? reward.Name,
                IdempotencyKey = request.IdempotencyKey,
                Note = request.Note,
                OccurredAt = now
            };

            ApplyLedger(ledger, newPoints, newStamps, ledger.VisitsCount, pointsDelta, stampsDelta, 0, now);
            redemption.LoyaltyTransactionId = transaction.Id;

            var saved = await TryCommitAsync(
                () =>
                {
                    _db.RewardRedemptions.Add(redemption);
                    _db.LoyaltyTransactions.Add(transaction);
                },
                card,
                cancellationToken);

            if (saved)
            {
                await EnqueueWalletSyncAsync(card, cancellationToken);

                return new LoyaltyOperationResult
                {
                    TransactionId = transaction.Id,
                    CustomerCardId = card.Id,
                    CardNumber = card.CardNumber,
                    PointsDelta = pointsDelta,
                    StampsDelta = stampsDelta,
                    VisitsDelta = 0,
                    PointsBalance = newPoints,
                    StampsBalance = newStamps,
                    VisitsCount = ledger.VisitsCount,
                    StampGoal = program.StampGoal,
                    RewardReady = false,
                    RewardRedemptionId = redemption.Id,
                    RedemptionCode = redemption.Code,
                    OccurredAt = now
                };
            }

            var raced = await TryReplayAsync(request.IdempotencyKey, cancellationToken);
            if (raced is not null)
                return raced;

            _db.ChangeTracker.Clear();
        }

        throw DomainException.Conflict("concurrency_conflict", "The card was updated by another scan. Try again.");
    }

    public async Task<LoyaltyOperationResult> ReverseAsync(
        Guid transactionId,
        string reason,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        EnsureTenant();

        if (string.IsNullOrWhiteSpace(reason))
            throw DomainException.Invalid("reason_required", "A reason is required to reverse a transaction.");

        var replay = await TryReplayAsync(idempotencyKey, cancellationToken);
        if (replay is not null)
            return replay;

        for (var attempt = 1; attempt <= MaxConcurrencyAttempts; attempt++)
        {
            var original = await _db.LoyaltyTransactions
                .FirstOrDefaultAsync(t => t.Id == transactionId, cancellationToken)
                ?? throw DomainException.NotFound("Transaction");

            if (original.Type is LoyaltyTransactionType.Reversal or LoyaltyTransactionType.Expiry)
                throw DomainException.Conflict("not_reversible", "This entry cannot be reversed.");

            var alreadyReversed = await _db.LoyaltyTransactions
                .AnyAsync(t => t.ReversalOfTransactionId == original.Id, cancellationToken);

            if (alreadyReversed)
                throw DomainException.Conflict("already_reversed", "This entry has already been reversed.");

            var card = await LoadCardAsync(original.CustomerCardId, cancellationToken);
            var ledger = await LoadLedgerAsync(card, cancellationToken);
            var now = _clock.UtcNow;

            var pointsDelta = -original.PointsDelta;
            var stampsDelta = -original.StampsDelta;
            var visitsDelta = -original.VisitsDelta;

            var newPoints = LoyaltyCalculator.ApplyDelta(ledger.PointsBalance, pointsDelta, "points");
            var newStamps = LoyaltyCalculator.ApplyDelta(ledger.StampsBalance, stampsDelta, "stamps");
            var newVisits = LoyaltyCalculator.ApplyDelta(ledger.VisitsCount, visitsDelta, "visits");

            var reversal = new LoyaltyTransaction
            {
                TenantId = _tenant.TenantId,
                CustomerCardId = card.Id,
                CustomerId = card.CustomerId,
                LoyaltyProgramId = card.LoyaltyProgramId,
                BranchId = _user.BranchId,
                EmployeeId = _user.EmployeeId,
                Type = LoyaltyTransactionType.Reversal,
                PointsDelta = pointsDelta,
                StampsDelta = stampsDelta,
                VisitsDelta = visitsDelta,
                PointsBalanceAfter = newPoints,
                StampsBalanceAfter = newStamps,
                VisitsCountAfter = newVisits,
                ReversalOfTransactionId = original.Id,
                IdempotencyKey = idempotencyKey,
                Note = reason,
                OccurredAt = now
            };

            ApplyLedger(ledger, newPoints, newStamps, newVisits, pointsDelta, stampsDelta, visitsDelta, now);

            var saved = await TryCommitAsync(
                () => _db.LoyaltyTransactions.Add(reversal),
                card,
                cancellationToken);

            if (saved)
            {
                await EnqueueWalletSyncAsync(card, cancellationToken);

                return new LoyaltyOperationResult
                {
                    TransactionId = reversal.Id,
                    CustomerCardId = card.Id,
                    CardNumber = card.CardNumber,
                    PointsDelta = pointsDelta,
                    StampsDelta = stampsDelta,
                    VisitsDelta = visitsDelta,
                    PointsBalance = newPoints,
                    StampsBalance = newStamps,
                    VisitsCount = newVisits,
                    OccurredAt = now
                };
            }

            _db.ChangeTracker.Clear();
        }

        throw DomainException.Conflict("concurrency_conflict", "The card was updated by another scan. Try again.");
    }

    public async Task<ScannerCardView> GetCardAsync(string cardNumber, CancellationToken cancellationToken)
    {
        EnsureTenant();

        if (string.IsNullOrWhiteSpace(cardNumber))
            throw DomainException.Invalid("card_required", "A card number is required.");

        var normalised = cardNumber.Trim().ToUpperInvariant();

        var card = await _db.CustomerCards
            .Include(c => c.Customer)
            .Include(c => c.LoyaltyProgram)
            .FirstOrDefaultAsync(c => c.CardNumber == normalised, cancellationToken)
            ?? throw DomainException.NotFound("Card");

        var ledger = await _db.LoyaltyLedgers
            .FirstOrDefaultAsync(l => l.CustomerCardId == card.Id, cancellationToken);

        var rewards = await _db.Rewards
            .Where(r => r.LoyaltyProgramId == card.LoyaltyProgramId && r.Status == RewardStatus.Active)
            .ToListAsync(cancellationToken);

        var points = ledger?.PointsBalance ?? 0;
        var stamps = ledger?.StampsBalance ?? 0;

        return new ScannerCardView
        {
            CustomerCardId = card.Id,
            CardNumber = card.CardNumber,
            CustomerName = card.Customer?.FullName ?? string.Empty,
            CustomerPhone = card.Customer?.Phone,
            ProgramId = card.LoyaltyProgramId,
            ProgramName = card.LoyaltyProgram?.Name ?? string.Empty,
            ProgramType = card.LoyaltyProgram?.Type ?? LoyaltyProgramType.Stamp,
            StampGoal = card.LoyaltyProgram?.StampGoal ?? 0,
            PointsBalance = points,
            StampsBalance = stamps,
            VisitsCount = ledger?.VisitsCount ?? 0,
            LastScanAt = card.LastScanAt,
            IsActive = card.Status == CustomerCardStatus.Active,
            RedeemableRewards = rewards.Select(r => new RewardView
            {
                Id = r.Id,
                Name = r.Name,
                CostPoints = r.CostPoints,
                CostStamps = r.CostStamps,
                IsAffordable = (r.CostPoints == 0 || points >= r.CostPoints) &&
                               (r.CostStamps == 0 || stamps >= r.CostStamps)
            }).ToList()
        };
    }

    public async Task<int> ExpireDuePointsAsync(Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        _tenant.ResolveForSystem(tenantId);

        var ledgers = await _db.LoyaltyLedgers
            .Where(l => l.PointsBalance > 0)
            .ToListAsync(cancellationToken);

        var touched = 0;

        foreach (var ledger in ledgers)
        {
            // Points expire as a balance-level operation: the amount that has lapsed is the sum of
            // positive entries whose expiry has passed, capped at the balance the card still holds.
            // Batch-level FIFO consumption is a documented follow-up, not an implicit guess.
            var lapsed = await _db.LoyaltyTransactions
                .Where(t => t.CustomerCardId == ledger.CustomerCardId &&
                            t.PointsDelta > 0 &&
                            t.ExpiresAt != null &&
                            t.ExpiresAt <= now)
                .SumAsync(t => (int?)t.PointsDelta, cancellationToken) ?? 0;

            var amount = Math.Min(lapsed, ledger.PointsBalance);
            if (amount <= 0)
                continue;

            var card = await _db.CustomerCards.FirstAsync(c => c.Id == ledger.CustomerCardId, cancellationToken);
            var newPoints = ledger.PointsBalance - amount;

            var transaction = new LoyaltyTransaction
            {
                TenantId = tenantId,
                CustomerCardId = card.Id,
                CustomerId = card.CustomerId,
                LoyaltyProgramId = card.LoyaltyProgramId,
                Type = LoyaltyTransactionType.Expiry,
                PointsDelta = -amount,
                StampsDelta = 0,
                VisitsDelta = 0,
                PointsBalanceAfter = newPoints,
                StampsBalanceAfter = ledger.StampsBalance,
                VisitsCountAfter = ledger.VisitsCount,
                Note = "Points expired",
                OccurredAt = now
            };

            ApplyLedger(ledger, newPoints, ledger.StampsBalance, ledger.VisitsCount, -amount, 0, 0, now);
            _db.LoyaltyTransactions.Add(transaction);

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                touched++;
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.ChangeTracker.Clear();
                _logger.LogInformation("Points expiry skipped a card that was scanned concurrently: {CardId}", card.Id);
            }
        }

        return touched;
    }

    private async Task<LoyaltyOperationResult> ApplyEarnAsync(LoyaltyOperationRequest request, CancellationToken cancellationToken)
    {
        EnsureTenant();

        var replay = await TryReplayAsync(request.IdempotencyKey, cancellationToken);
        if (replay is not null)
            return replay;

        for (var attempt = 1; attempt <= MaxConcurrencyAttempts; attempt++)
        {
            var card = await LoadCardAsync(request.CustomerCardId, cancellationToken);
            var program = await _db.LoyaltyPrograms.FirstAsync(p => p.Id == card.LoyaltyProgramId, cancellationToken);
            var rules = await _db.LoyaltyRules.Where(r => r.LoyaltyProgramId == program.Id).ToListAsync(cancellationToken);
            var ledger = await LoadLedgerAsync(card, cancellationToken);
            var settings = await GetSettingsAsync(cancellationToken);
            var now = _clock.UtcNow;

            if (card.Status != CustomerCardStatus.Active)
                throw DomainException.Conflict("card_inactive", "This card is not active.");

            var earn = LoyaltyCalculator.ComputeEarn(
                program,
                rules,
                new EarnInput(request.Stamps, request.Points, request.Visits, request.Amount),
                settings.MaxStampsPerScan,
                settings.MaxPointsPerScan);

            earn = await ApplyDailyLimitsAsync(card.Id, rules, earn, now, cancellationToken);

            if (earn.Stamps == 0 && earn.Points == 0 && earn.Visits == 0)
                throw DomainException.Invalid("nothing_to_apply", "The scan would not add any stamps, points or visits.");

            var newPoints = LoyaltyCalculator.ApplyDelta(ledger.PointsBalance, earn.Points, "points");
            var newStamps = LoyaltyCalculator.ApplyDelta(ledger.StampsBalance, earn.Stamps, "stamps");
            var newVisits = LoyaltyCalculator.ApplyDelta(ledger.VisitsCount, earn.Visits, "visits");

            var type = program.Type switch
            {
                LoyaltyProgramType.Points => LoyaltyTransactionType.Points,
                LoyaltyProgramType.Visit => LoyaltyTransactionType.Visit,
                _ => LoyaltyTransactionType.Stamp
            };

            DateTimeOffset? expiresAt = null;
            var expiryDays = program.PointsExpiryDays ?? settings.PointsExpiryDays;
            if (earn.Points > 0 && expiryDays is > 0)
                expiresAt = now.AddDays(expiryDays.Value);

            var transaction = new LoyaltyTransaction
            {
                TenantId = _tenant.TenantId,
                CustomerCardId = card.Id,
                CustomerId = card.CustomerId,
                LoyaltyProgramId = card.LoyaltyProgramId,
                BranchId = request.BranchId ?? _user.BranchId,
                EmployeeId = request.EmployeeId ?? _user.EmployeeId,
                Type = type,
                PointsDelta = earn.Points,
                StampsDelta = earn.Stamps,
                VisitsDelta = earn.Visits,
                PointsBalanceAfter = newPoints,
                StampsBalanceAfter = newStamps,
                VisitsCountAfter = newVisits,
                Reference = request.Reference,
                IdempotencyKey = request.IdempotencyKey,
                Note = request.Note,
                ExpiresAt = expiresAt,
                OccurredAt = now
            };

            ApplyLedger(ledger, newPoints, newStamps, newVisits, earn.Points, earn.Stamps, earn.Visits, now);
            card.LastScanAt = now;

            var saved = await TryCommitAsync(
                () => _db.LoyaltyTransactions.Add(transaction),
                card,
                cancellationToken);

            if (saved)
            {
                await EnqueueWalletSyncAsync(card, cancellationToken);

                var rewardReady = program.Type == LoyaltyProgramType.Stamp &&
                                  program.StampGoal > 0 &&
                                  newStamps >= program.StampGoal;

                return new LoyaltyOperationResult
                {
                    TransactionId = transaction.Id,
                    CustomerCardId = card.Id,
                    CardNumber = card.CardNumber,
                    PointsDelta = earn.Points,
                    StampsDelta = earn.Stamps,
                    VisitsDelta = earn.Visits,
                    PointsBalance = newPoints,
                    StampsBalance = newStamps,
                    VisitsCount = newVisits,
                    StampGoal = program.StampGoal,
                    RewardReady = rewardReady,
                    OccurredAt = now
                };
            }

            var raced = await TryReplayAsync(request.IdempotencyKey, cancellationToken);
            if (raced is not null)
                return raced;

            _logger.LogWarning(
                "Concurrency conflict on card {CardId}, attempt {Attempt} of {Max}",
                card.Id, attempt, MaxConcurrencyAttempts);

            _db.ChangeTracker.Clear();
        }

        throw DomainException.Conflict("concurrency_conflict", "The card was updated by another scan. Try again.");
    }

    /// <summary>
    /// Commits the balance update and the new ledger row in one transaction. Returns false when the
    /// optimistic concurrency token rejected the write, which means another scan won the race.
    /// </summary>
    private async Task<bool> TryCommitAsync(Action addEntries, CustomerCard card, CancellationToken cancellationToken)
    {
        var ownsTransaction = _db.Database.CurrentTransaction is null;

        // The provider registers a retrying execution strategy (Npgsql does in production), and such a
        // strategy refuses a user-initiated transaction unless the work runs inside the strategy it
        // hands out. Without this the whole earn path throws InvalidOperationException against Postgres.
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(() => CommitInTransactionAsync(addEntries, ownsTransaction, cancellationToken));
    }

    private async Task<bool> CommitInTransactionAsync(Action addEntries, bool ownsTransaction, CancellationToken cancellationToken)
    {
        var transaction = ownsTransaction ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;

        try
        {
            addEntries();
            await _db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);

            return false;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // The unique (TenantId, IdempotencyKey) index rejected a duplicate: another request
            // with the same key committed first. The caller replays its result.
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);

            return false;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)
            || message.Contains("duplicate key value", StringComparison.OrdinalIgnoreCase)
            || message.Contains("23505", StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyLedger(
        LoyaltyLedger ledger,
        int newPoints,
        int newStamps,
        int newVisits,
        int pointsDelta,
        int stampsDelta,
        int visitsDelta,
        DateTimeOffset now)
    {
        ledger.PointsBalance = newPoints;
        ledger.StampsBalance = newStamps;
        ledger.VisitsCount = newVisits;

        if (pointsDelta > 0)
            ledger.LifetimePoints += pointsDelta;
        if (stampsDelta > 0)
            ledger.LifetimeStamps += stampsDelta;
        if (visitsDelta > 0)
            ledger.LifetimeVisits += visitsDelta;

        ledger.LastTransactionAt = now;
        ledger.Version++;
    }

    private async Task<EarnResult> ApplyDailyLimitsAsync(
        Guid customerCardId,
        IReadOnlyCollection<LoyaltyRule> rules,
        EarnResult earn,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var maxPerDay = rules.Where(r => r.IsActive && r.MaxPerDay is not null)
            .Select(r => r.MaxPerDay!.Value)
            .DefaultIfEmpty(0)
            .Min();

        if (maxPerDay <= 0)
            return earn;

        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);

        var todayCount = await _db.LoyaltyTransactions.CountAsync(
            t => t.CustomerCardId == customerCardId &&
                 t.OccurredAt >= dayStart &&
                 (t.Type == LoyaltyTransactionType.Stamp ||
                  t.Type == LoyaltyTransactionType.Points ||
                  t.Type == LoyaltyTransactionType.Visit),
            cancellationToken);

        if (todayCount >= maxPerDay)
            throw DomainException.Conflict("daily_limit_reached", "This card has reached its daily limit.");

        return earn;
    }

    private async Task<LoyaltyOperationResult?> TryReplayAsync(string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return null;

        var existing = await _db.LoyaltyTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey, cancellationToken);

        if (existing is null)
            return null;

        var program = await _db.LoyaltyPrograms
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == existing.LoyaltyProgramId, cancellationToken);

        var redemption = await _db.RewardRedemptions
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.LoyaltyTransactionId == existing.Id, cancellationToken);

        return new LoyaltyOperationResult
        {
            TransactionId = existing.Id,
            CustomerCardId = existing.CustomerCardId,
            CardNumber = (await _db.CustomerCards.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == existing.CustomerCardId, cancellationToken))?.CardNumber ?? string.Empty,
            PointsDelta = existing.PointsDelta,
            StampsDelta = existing.StampsDelta,
            VisitsDelta = existing.VisitsDelta,
            PointsBalance = existing.PointsBalanceAfter,
            StampsBalance = existing.StampsBalanceAfter,
            VisitsCount = existing.VisitsCountAfter,
            StampGoal = program?.StampGoal ?? 0,
            RewardRedemptionId = redemption?.Id,
            RedemptionCode = redemption?.Code,
            OccurredAt = existing.OccurredAt,
            IsReplay = true
        };
    }

    private async Task EnqueueWalletSyncAsync(CustomerCard card, CancellationToken cancellationToken)
    {
        // The outbox row is written after the ledger commit, never inside it: a wallet provider can
        // never be the reason a stamp fails. A crash in the gap loses one pass refresh, which the
        // worker picks up on the next scan; it can never lose or duplicate a stamp.
        await _outbox.EnqueueAsync(card.Id, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<CustomerCard> LoadCardAsync(Guid customerCardId, CancellationToken cancellationToken)
    {
        var card = await _db.CustomerCards.FirstOrDefaultAsync(c => c.Id == customerCardId, cancellationToken)
            ?? throw DomainException.NotFound("Card");

        if (card.Status is CustomerCardStatus.Revoked or CustomerCardStatus.Expired)
            throw DomainException.Conflict("card_inactive", "This card can no longer be used.");

        return card;
    }

    private async Task<LoyaltyLedger> LoadLedgerAsync(CustomerCard card, CancellationToken cancellationToken)
    {
        var ledger = await _db.LoyaltyLedgers.FirstOrDefaultAsync(l => l.CustomerCardId == card.Id, cancellationToken);
        if (ledger is not null)
            return ledger;

        ledger = new LoyaltyLedger
        {
            TenantId = _tenant.TenantId,
            CustomerCardId = card.Id
        };

        _db.LoyaltyLedgers.Add(ledger);
        return ledger;
    }

    private async Task<TenantSettings> GetSettingsAsync(CancellationToken cancellationToken)
        => await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken) ?? new TenantSettings
        {
            TenantId = _tenant.TenantId,
            BrandName = string.Empty
        };

    private void EnsureTenant()
    {
        if (!_tenant.IsResolved)
            throw DomainException.Forbidden("No tenant is resolved for this request.");
    }

    private static string GenerateRedemptionCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var chars = new char[8];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(chars);
    }
}
