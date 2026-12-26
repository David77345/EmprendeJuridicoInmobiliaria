using Dapper;
using Npgsql;

namespace Emprendemos.Infrastructure;

public sealed class Database(NpgsqlDataSource dataSource)
{
    public async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return connection;
    }

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            return await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT true", cancellationToken: cancellationToken));
        }
        catch
        {
            return false;
        }
    }
}
