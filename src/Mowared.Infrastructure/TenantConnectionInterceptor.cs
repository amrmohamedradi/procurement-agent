using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Mowared.Infrastructure;

/// <summary>
/// Tells PostgreSQL which contractor each connection works for. Row-level security reads this value.
/// It is written on every open, even when empty, so a pooled connection never keeps the previous one.
/// </summary>
internal sealed class TenantConnectionInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection, eventData.Context);
        try { command.ExecuteNonQuery(); }
        catch { connection.Close(); throw; }
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection, eventData.Context);
        // If the user leaves right now, the connection would stay open without a contractor. Closed, the next use opens it again.
        try { await command.ExecuteNonQueryAsync(cancellationToken); }
        catch { await connection.CloseAsync(); throw; }
    }

    private static DbCommand CreateCommand(DbConnection connection, DbContext? context)
    {
        var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.contractor_id', @contractor, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "contractor";
        parameter.Value = (context as MowaredDbContext)?.CurrentContractorId?.ToString() ?? "";
        command.Parameters.Add(parameter);
        return command;
    }
}

public static class MowaredDatabaseOptions
{
    private static readonly TenantConnectionInterceptor Interceptor = new();

    /// <summary>The only supported way to configure the context, so the interceptor is never forgotten.</summary>
    public static DbContextOptionsBuilder<MowaredDbContext> UseMowaredDatabase(
        this DbContextOptionsBuilder<MowaredDbContext> builder, string connectionString)
    {
        ((DbContextOptionsBuilder)builder).UseMowaredDatabase(connectionString);
        return builder;
    }

    public static DbContextOptionsBuilder UseMowaredDatabase(this DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString).UseSnakeCaseNamingConvention().AddInterceptors(Interceptor);
}
