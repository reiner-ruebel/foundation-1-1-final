using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;

namespace Foundation.Dotnet.Infrastructure.Notifications;

/// <summary>
/// Scoped state shared by the notification SaveChanges and transaction
/// interceptors. It emits only opaque recipient invalidations after commit.
/// </summary>
public sealed class FoundationNotificationInvalidationCommitTracker(
    IFoundationNotificationInvalidationPublisher? publisher = null)
{
    private readonly HashSet<Guid> currentSaveRecipients = [];
    private readonly HashSet<Guid> currentTransactionRecipients = [];

    public void Capture(FoundationDbContext? db)
    {
        currentSaveRecipients.Clear();
        if (db is null)
        {
            return;
        }

        foreach (var entry in db.ChangeTracker.Entries<FoundationNotificationItem>())
        {
            var isNotificationStateChange = entry.State == EntityState.Added ||
                (entry.State == EntityState.Modified &&
                 (entry.Property(item => item.ReadAtUtc).IsModified ||
                  entry.Property(item => item.DismissedAtUtc).IsModified));
            if (!isNotificationStateChange ||
                !FoundationNotificationSubjectKey.TryParseStorageKey(
                    entry.Entity.RecipientSubjectKey,
                    out var subjectKey) ||
                subjectKey is null)
            {
                continue;
            }

            currentSaveRecipients.Add(subjectKey.UserId);
        }
    }

    public void SaveCompleted(bool hasExplicitTransaction)
    {
        if (hasExplicitTransaction)
        {
            currentTransactionRecipients.UnionWith(currentSaveRecipients);
            currentSaveRecipients.Clear();
            return;
        }

        PublishAndClear(currentSaveRecipients);
    }

    public async Task SaveCompletedAsync(
        bool hasExplicitTransaction,
        CancellationToken cancellationToken)
    {
        if (hasExplicitTransaction)
        {
            currentTransactionRecipients.UnionWith(currentSaveRecipients);
            currentSaveRecipients.Clear();
            return;
        }

        await PublishAndClearAsync(currentSaveRecipients, cancellationToken);
    }

    public void SaveFailed() => currentSaveRecipients.Clear();

    public void TransactionStarted()
    {
        currentSaveRecipients.Clear();
        currentTransactionRecipients.Clear();
    }

    public void TransactionCommitted() => PublishAndClear(currentTransactionRecipients);

    public Task TransactionCommittedAsync(CancellationToken cancellationToken) =>
        PublishAndClearAsync(currentTransactionRecipients, cancellationToken);

    public void TransactionFailedOrRolledBack()
    {
        currentSaveRecipients.Clear();
        currentTransactionRecipients.Clear();
    }

    private void PublishAndClear(HashSet<Guid> recipients)
    {
        var snapshot = recipients.ToArray();
        recipients.Clear();
        if (publisher is null)
        {
            return;
        }

        foreach (var userId in snapshot)
        {
            publisher.PublishAsync(
                    FoundationNotificationSubjectKeys.FromAuthenticatedUserId(userId),
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();
        }
    }

    private async Task PublishAndClearAsync(
        HashSet<Guid> recipients,
        CancellationToken cancellationToken)
    {
        var snapshot = recipients.ToArray();
        recipients.Clear();
        if (publisher is null)
        {
            return;
        }

        foreach (var userId in snapshot)
        {
            await publisher.PublishAsync(
                FoundationNotificationSubjectKeys.FromAuthenticatedUserId(userId),
                cancellationToken);
        }
    }
}

public sealed class FoundationNotificationSaveChangesInterceptor(
    FoundationNotificationInvalidationCommitTracker tracker) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        tracker.Capture(eventData.Context as FoundationDbContext);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        tracker.Capture(eventData.Context as FoundationDbContext);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        tracker.SaveCompleted(eventData.Context?.Database.CurrentTransaction is not null);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await tracker.SaveCompletedAsync(
            eventData.Context?.Database.CurrentTransaction is not null,
            cancellationToken);
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => tracker.SaveFailed();

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        tracker.SaveFailed();
        return Task.CompletedTask;
    }
}

public sealed class FoundationNotificationTransactionInterceptor(
    FoundationNotificationInvalidationCommitTracker tracker) : DbTransactionInterceptor
{
    public override DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result)
    {
        tracker.TransactionStarted();
        return result;
    }

    public override ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        tracker.TransactionStarted();
        return ValueTask.FromResult(result);
    }

    public override void TransactionCommitted(
        DbTransaction transaction,
        TransactionEndEventData eventData) => tracker.TransactionCommitted();

    public override Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) =>
        tracker.TransactionCommittedAsync(cancellationToken);

    public override void TransactionRolledBack(
        DbTransaction transaction,
        TransactionEndEventData eventData) => tracker.TransactionFailedOrRolledBack();

    public override Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        tracker.TransactionFailedOrRolledBack();
        return Task.CompletedTask;
    }

    public override void TransactionFailed(
        DbTransaction transaction,
        TransactionErrorEventData eventData) => tracker.TransactionFailedOrRolledBack();

    public override Task TransactionFailedAsync(
        DbTransaction transaction,
        TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        tracker.TransactionFailedOrRolledBack();
        return Task.CompletedTask;
    }
}
