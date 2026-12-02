using System.Data;
using CapitalProjects.Web.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CapitalProjects.Web.Services;

public sealed class TransactionService(
    CapitalProjectsDbContext database)
{
    public async Task<IResult> ExecuteAsync(
        Func<Task<IResult>> operation,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await database.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        try
        {
            var result = await operation();

            if (result is IStatusCodeHttpResult status &&
                status.StatusCode is >= 200 and < 300)
            {
                await transaction.CommitAsync(
                    cancellationToken);

                return result;
            }

            await transaction.RollbackAsync(
                cancellationToken);

            database.ChangeTracker.Clear();

            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(
                CancellationToken.None);

            database.ChangeTracker.Clear();

            return Results.Conflict(new
            {
                code = "CONCURRENT_CHANGE"
            });
        }
        catch (Exception exception)
            when (IsConcurrencyConflict(exception))
        {
            await transaction.RollbackAsync(
                CancellationToken.None);

            database.ChangeTracker.Clear();

            return Results.Conflict(new
            {
                code = "TRANSACTION_CONFLICT",
                message = "Reload current state before retrying."
            });
        }
    }

    private static bool IsConcurrencyConflict(
        Exception exception)
    {
        while (exception is not null)
        {
            if (exception is PostgresException postgres &&
                postgres.SqlState is "40001" or "40P01")
            {
                return true;
            }

            if (exception.InnerException is null)
            {
                break;
            }

            exception = exception.InnerException;
        }

        return false;
    }
}