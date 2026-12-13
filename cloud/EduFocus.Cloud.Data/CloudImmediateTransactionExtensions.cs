using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EduFocus.Cloud.Data;

public static class CloudImmediateTransactionExtensions
{
    /// <summary>
    /// Opens the underlying SQLite connection (triggering <see cref="SqlitePragmaInterceptor"/>
    /// for <c>PRAGMA busy_timeout = 30000; PRAGMA foreign_keys = ON;</c>) and begins an immediate
    /// write transaction (<c>BEGIN IMMEDIATE</c>, <c>deferred: false</c>) enlisted on
    /// <paramref name="context"/>. Acquiring the write lock upfront allows SQLite WAL writers to
    /// wait up to <c>busy_timeout</c> instead of failing immediately with <c>SQLITE_BUSY_SNAPSHOT</c>
    /// when upgrading a deferred read snapshot.
    /// </summary>
    public static async Task<CloudImmediateTransaction> BeginImmediateTransactionAsync(
        this CloudDbContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        SqliteTransaction? sqliteTransaction = null;
        IDbContextTransaction? efTransaction = null;
        try
        {
            if (context.Database.GetDbConnection() is not SqliteConnection sqliteConnection)
            {
                throw new InvalidOperationException("The CloudDbContext connection must be a SqliteConnection.");
            }

            sqliteTransaction = sqliteConnection.BeginTransaction(deferred: false);
            efTransaction = await context.Database
                .UseTransactionAsync(sqliteTransaction, cancellationToken)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException("Could not attach immediate SQLite transaction to CloudDbContext.");

            return new CloudImmediateTransaction(context, sqliteTransaction, efTransaction);
        }
        catch
        {
            if (efTransaction is not null)
            {
                await efTransaction.DisposeAsync().ConfigureAwait(false);
            }

            if (sqliteTransaction is not null)
            {
                await sqliteTransaction.DisposeAsync().ConfigureAwait(false);
            }

            await context.Database.CloseConnectionAsync().ConfigureAwait(false);
            throw;
        }
    }
}

public sealed class CloudImmediateTransaction : IAsyncDisposable
{
    private readonly CloudDbContext _context;
    private readonly SqliteTransaction _sqliteTransaction;
    private readonly IDbContextTransaction _efTransaction;
    private bool _completed;
    private bool _disposed;

    public CloudImmediateTransaction(
        CloudDbContext context,
        SqliteTransaction sqliteTransaction,
        IDbContextTransaction efTransaction)
    {
        _context = context;
        _sqliteTransaction = sqliteTransaction;
        _efTransaction = efTransaction;
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            throw new InvalidOperationException("The transaction has already been completed.");
        }

        await _efTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await _context.Database.UseTransactionAsync(null, cancellationToken).ConfigureAwait(false);
        _completed = true;
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            return;
        }

        await _efTransaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        await _context.Database.UseTransactionAsync(null, cancellationToken).ConfigureAwait(false);
        _completed = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (!_completed)
            {
                try
                {
                    await _efTransaction.RollbackAsync().ConfigureAwait(false);
                }
                catch
                {
                }

                try
                {
                    await _context.Database.UseTransactionAsync(null).ConfigureAwait(false);
                }
                catch
                {
                }
            }

            await _efTransaction.DisposeAsync().ConfigureAwait(false);
            await _sqliteTransaction.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await _context.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
