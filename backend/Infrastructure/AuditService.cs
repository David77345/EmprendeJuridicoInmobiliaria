using System.Text.Json;
using Dapper;
using Npgsql;

namespace Emprendemos.Infrastructure;

public sealed class AuditService(Database database, CurrentUser currentUser)
{
    public async Task WriteAsync(
        string action,
        string? entityType = null,
        Guid? entityId = null,
        string outcome = "Success",
        string? reason = null,
        object? details = null,
        CancellationToken cancellationToken = default,
        NpgsqlTransaction? transaction = null)
    {
        const string sql = """
            INSERT INTO audit.audit_events
            (id,user_account_id,username,action,entity_type,entity_id,outcome,reason,details,ip_address,correlation_id)
            VALUES (@Id,@UserAccountId,@Username,@Action,@EntityType,@EntityId,@Outcome,@Reason,CAST(@Details AS jsonb),@IpAddress,@CorrelationId)
            """;

        var parameters = new
        {
            Id = Guid.NewGuid(),
            UserAccountId = currentUser.UserId,
            Username = currentUser.Username,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Outcome = outcome,
            Reason = reason,
            Details = details is null ? null : JsonSerializer.Serialize(details),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId
        };
        if (transaction is not null)
        {
            await transaction.Connection!.ExecuteAsync(new CommandDefinition(sql, parameters, transaction,
                cancellationToken: cancellationToken));
            return;
        }
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }
}
