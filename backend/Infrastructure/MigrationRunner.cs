using Dapper;
using System.Text.RegularExpressions;

namespace Emprendemos.Infrastructure;

public sealed class MigrationRunner(Database database, IConfiguration configuration, ILogger<MigrationRunner> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        var path = configuration["Migrations:Path"] ?? "/migrations";
        if (!Directory.Exists(path))
        {
            throw new InvalidOperationException($"No se encontró el directorio de migraciones {path}.");
        }

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_lock(14203)", cancellationToken: cancellationToken));
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                CREATE SCHEMA IF NOT EXISTS system;
                CREATE TABLE IF NOT EXISTS system.schema_migrations(
                    migration_name varchar(300) PRIMARY KEY,
                    applied_at timestamptz NOT NULL DEFAULT now()
                );
                """, cancellationToken: cancellationToken));

            foreach (var file in Directory.GetFiles(path, "*.sql").OrderBy(file => Path.GetFileName(file), StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                var applied = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                    "SELECT EXISTS(SELECT 1 FROM system.schema_migrations WHERE migration_name=@Name)",
                    new { Name = name }, cancellationToken: cancellationToken));
                if (applied) continue;

                logger.LogInformation("Aplicando migración {Migration}.", name);
                var sql = await File.ReadAllTextAsync(file, cancellationToken);
                // Existing standalone migration files use BEGIN/COMMIT. The runner owns the
                // transaction so the schema change and its marker commit together.
                sql = Regex.Replace(sql, @"\A\s*BEGIN\s*;", "", RegexOptions.IgnoreCase);
                sql = Regex.Replace(sql, @"COMMIT\s*;\s*\z", "", RegexOptions.IgnoreCase);
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await connection.ExecuteAsync(new CommandDefinition(sql, transaction: transaction, commandTimeout: 180, cancellationToken: cancellationToken));
                await connection.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO system.schema_migrations(migration_name) VALUES (@Name)",
                    new { Name = name }, transaction: transaction, cancellationToken: cancellationToken));
                await transaction.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            await connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_unlock(14203)", cancellationToken: CancellationToken.None));
        }
    }
}
