using BarberBooking.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BarberBooking.Infrastructure.Persistence;

/// <summary>
/// <see cref="IScheduleLock"/> with SQL Server application locks (sp_getapplock). The locks are owned by
/// the transaction, so SQL Server releases them on commit, rollback, or if the connection dies.
/// </summary>
public sealed class SqlServerScheduleLock(BarberBookingDbContext db) : IScheduleLock
{
    /// <summary>How long a request waits for another booking on the same staff day to finish.</summary>
    public const int LockTimeoutMilliseconds = 10_000;

    public async Task<IScheduleLockScope?> AcquireAsync(
        IReadOnlyList<string> resources, CancellationToken cancellationToken = default)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var resource in resources)
            {
                // Return value: 0 = granted, 1 = granted after waiting, < 0 = timeout / deadlock / error.
                var result = await db.Database.SqlQuery<int>($"""
                    DECLARE @result int;
                    EXEC @result = sp_getapplock
                        @Resource = {resource},
                        @LockMode = 'Exclusive',
                        @LockOwner = 'Transaction',
                        @LockTimeout = {LockTimeoutMilliseconds};
                    SELECT @result AS [Value];
                    """).ToListAsync(cancellationToken);

                if (result.Single() < 0)
                {
                    await transaction.DisposeAsync();   // rolls back, releasing locks taken so far
                    return null;
                }
            }

            return new Scope(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class Scope(IDbContextTransaction transaction) : IScheduleLockScope
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => transaction.CommitAsync(cancellationToken);

        // Without a commit this rolls back.
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
