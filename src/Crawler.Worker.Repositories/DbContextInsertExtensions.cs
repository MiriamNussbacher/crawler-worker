using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Repositories;

internal static class DbContextInsertExtensions
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    /// <summary>
    /// Inserts the entities in one SaveChanges. Returns false, and inserts nothing, if a unique index rejects
    /// any of them (another delivery of the same message already wrote that row). The entities are detached either way.
    /// </summary>
    public static async Task<bool> TryInsertAsync<TEntity>(
        this DbContext dbContext, IReadOnlyCollection<TEntity> entities, CancellationToken cancellationToken)
        where TEntity : class
    {
        dbContext.AddRange(entities);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return false;
        }
        finally
        {
            foreach (var entity in entities)
            {
                dbContext.Entry(entity).State = EntityState.Detached;
            }
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation };
}
