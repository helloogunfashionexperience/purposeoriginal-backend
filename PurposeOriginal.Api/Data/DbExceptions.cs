using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PurposeOriginal.Api.Data;

public static class DbExceptions
{
    /// <summary>A unique index rejected the save (e.g. two identical submissions arriving at the same moment).</summary>
    public static bool IsUniqueViolation(this DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    /// <summary>A foreign key rejected the save or delete (e.g. deleting a team that just got a volunteer).</summary>
    public static bool IsForeignKeyViolation(this DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };
}
