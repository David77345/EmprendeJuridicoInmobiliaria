using Dapper;
using Emprendemos.Domain;
using Microsoft.AspNetCore.Identity;

namespace Emprendemos.Infrastructure;

public sealed class DbInitializer(
    Database database,
    IConfiguration configuration,
    IPasswordHasher<UserAccount> passwordHasher,
    ILogger<DbInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var systemName=configuration["Bootstrap:SystemUsername"]?.Trim();
        var supportName=configuration["Bootstrap:DeveloperUsername"]?.Trim();
        if(!string.IsNullOrWhiteSpace(systemName)&&systemName.Equals(supportName,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Las cuentas principal y de soporte deben tener nombres distintos.");
        for (var attempt = 1; attempt <= 30; attempt++)
        {
            try
            {
                await using var connection = await database.OpenConnectionAsync(cancellationToken);
                var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                    "SELECT to_regclass('security.user_accounts') IS NOT NULL",
                    cancellationToken: cancellationToken));
                if (!exists) throw new InvalidOperationException("El esquema inicial todavía no está disponible.");

                await SeedAccountAsync(connection,
                    configuration["Bootstrap:SystemUsername"],
                    Decode(configuration["Bootstrap:SystemPasswordBase64"]),
                    "Administración principal",
                    "SystemAdministrator",
                    cancellationToken);

                await SeedAccountAsync(connection,
                    configuration["Bootstrap:DeveloperUsername"],
                    Decode(configuration["Bootstrap:DeveloperPasswordBase64"]),
                    "Soporte técnico",
                    "DeveloperAdministrator",
                    cancellationToken);

                logger.LogInformation("Base de datos disponible e inicialización completada.");
                return;
            }
            catch (Exception ex) when (attempt < 30)
            {
                logger.LogWarning(ex, "Esperando PostgreSQL. Intento {Attempt}/30.", attempt);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }

        throw new InvalidOperationException("No fue posible inicializar la base de datos.");
    }

    private static string? Decode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(value)); }
        catch (FormatException) { throw new InvalidOperationException("La contraseña de bootstrap no está codificada correctamente."); }
    }

    private async Task SeedAccountAsync(
        Npgsql.NpgsqlConnection connection,
        string? username,
        string? password,
        string displayName,
        string accountType,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username)) return;

        var count = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM security.user_accounts WHERE username=@Username",
            new { Username = username.Trim().ToLowerInvariant() }, cancellationToken: cancellationToken));

        if (count > 0) return;
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
            throw new InvalidOperationException($"La contraseña inicial de {username} debe tener al menos 12 caracteres.");

        var account = new UserAccount(Guid.NewGuid(), username.Trim().ToLowerInvariant(), displayName, string.Empty,
            accountType, true, false, 0, null, null, DateTime.UtcNow, DateTime.UtcNow);
        var hash = passwordHasher.HashPassword(account, password);

        const string sql = """
            INSERT INTO security.user_accounts
            (id,username,display_name,password_hash,account_type,is_active,must_change_password)
            VALUES (@Id,@Username,@DisplayName,@PasswordHash,@AccountType,true,false)
            """;
        await connection.ExecuteAsync(new CommandDefinition(sql, new
        {
            account.Id,
            account.Username,
            account.DisplayName,
            PasswordHash = hash,
            account.AccountType
        }, cancellationToken: cancellationToken));
        logger.LogInformation("Cuenta inicial creada: {Username} ({AccountType}).", account.Username, account.AccountType);
    }
}
