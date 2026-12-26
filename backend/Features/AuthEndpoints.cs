using System.Security.Claims;
using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace Emprendemos.Features;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", LoginAsync).AllowAnonymous();
        group.MapPost("/logout", LogoutAsync).RequireAuthorization();
        group.MapGet("/me", Me).RequireAuthorization();
        group.MapPost("/change-password", ChangePasswordAsync).RequireAuthorization();
        group.MapGet("/accounts", ListAccountsAsync).RequireAuthorization();
        group.MapPut("/accounts/{id:guid}/active", SetAccountActiveAsync).RequireAuthorization();

        return app;
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        HttpContext context,
        Database database,
        IPasswordHasher<UserAccount> passwordHasher,
        CancellationToken cancellationToken)
    {
        var username = request.Username?.Trim().ToLowerInvariant();
        var password = request.Password;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return Results.BadRequest(new { message = "Usuario y contraseña son obligatorios." });

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var account = await connection.QuerySingleOrDefaultAsync<UserAccount>(new CommandDefinition(
            "SELECT * FROM security.user_accounts WHERE username=@Username",
            new { Username = username }, cancellationToken: cancellationToken));

        var ip = context.Connection.RemoteIpAddress?.ToString();
        if (account is null || !account.IsActive)
        {
            await RecordAttemptAsync(connection, username, false, ip, "Credenciales inválidas", cancellationToken);
            return Results.Json(new { message = "Credenciales inválidas." }, statusCode: 401);
        }

        if (account.LockoutEndAt is { } lockout && lockout > DateTime.UtcNow)
        {
            await RecordAttemptAsync(connection, username, false, ip, "Cuenta bloqueada temporalmente", cancellationToken);
            return Results.Json(new { message = "La cuenta está bloqueada temporalmente. Intente más tarde." }, statusCode: 423);
        }

        var verification = passwordHasher.VerifyHashedPassword(account, account.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
        {
            var failures = account.FailedLoginCount + 1;
            var lockoutEnd = failures >= 5 ? DateTime.UtcNow.AddMinutes(15) : (DateTime?)null;
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE security.user_accounts SET failed_login_count=@Failures,lockout_end_at=@LockoutEnd,updated_at=now() WHERE id=@Id",
                new { Failures = failures >= 5 ? 0 : failures, LockoutEnd = lockoutEnd, account.Id }, cancellationToken: cancellationToken));
            await RecordAttemptAsync(connection, username, false, ip, "Credenciales inválidas", cancellationToken);
            return Results.Json(new { message = "Credenciales inválidas." }, statusCode: 401);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            var newHash = passwordHasher.HashPassword(account, password);
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE security.user_accounts SET password_hash=@Hash,updated_at=now() WHERE id=@Id",
                new { Hash = newHash, account.Id }, cancellationToken: cancellationToken));
        }

        var sessionId = Guid.NewGuid();
        var expires = DateTimeOffset.UtcNow.AddHours(8);
        var userAgent = context.Request.Headers.UserAgent.ToString();
        if (userAgent.Length > 500) userAgent = userAgent[..500];

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE security.user_accounts SET failed_login_count=0,lockout_end_at=NULL,last_login_at=now(),updated_at=now() WHERE id=@Id;
            INSERT INTO security.user_sessions(id,user_account_id,expires_at,ip_address,user_agent)
            VALUES (@SessionId,@Id,@Expires,@Ip,@UserAgent);
            """, new
        {
            account.Id,
            SessionId = sessionId,
            Expires = expires,
            Ip = ip,
            UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent
        }, cancellationToken: cancellationToken));
        await RecordAttemptAsync(connection, username, true, ip, null, cancellationToken);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.Username),
            new Claim("display_name", account.DisplayName),
            new Claim("account_type", account.AccountType),
            new Claim("session_id", sessionId.ToString())
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), new AuthenticationProperties
        {
            IsPersistent = false,
            ExpiresUtc = expires,
            AllowRefresh = false
        });
        var csrfToken = CsrfMiddleware.IssueToken(context);

        return Results.Ok(new
        {
            user = new { account.Id, account.Username, account.DisplayName, account.AccountType, account.MustChangePassword },
            csrfToken
        });
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, Database database, CurrentUser currentUser, AuditService audit, CancellationToken cancellationToken)
    {
        var sessionClaim = context.User.FindFirstValue("session_id");
        if (Guid.TryParse(sessionClaim, out var sessionId))
        {
            await using var connection = await database.OpenConnectionAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE security.user_sessions SET revoked_at=now() WHERE id=@Id AND revoked_at IS NULL",
                new { Id = sessionId }, cancellationToken: cancellationToken));
        }
        await audit.WriteAsync("Auth.Logout", "UserAccount", currentUser.UserId, cancellationToken: cancellationToken);
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        context.Response.Cookies.Delete("XSRF-TOKEN");
        return Results.NoContent();
    }

    private static IResult Me(HttpContext context)
    {
        var csrfToken = CsrfMiddleware.IssueToken(context);
        return Results.Ok(new
        {
            user = new
            {
                id = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
                username = context.User.Identity?.Name,
                displayName = context.User.FindFirstValue("display_name"),
                accountType = context.User.FindFirstValue("account_type")
            },
            csrfToken
        });
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        HttpContext context,
        CurrentUser currentUser,
        Database database,
        IPasswordHasher<UserAccount> passwordHasher,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        var currentPassword = request.CurrentPassword;
        var newPassword = request.NewPassword;
        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
            return Results.BadRequest(new { message = "Debe indicar la contraseña actual y la nueva." });
        if (newPassword.Length is <12 or >256)
            return Results.BadRequest(new { message = "La nueva contraseña debe tener entre 12 y 256 caracteres." });
        if (newPassword == currentPassword)
            return Results.BadRequest(new { message = "La nueva contraseña debe ser distinta." });
        if (currentUser.UserId is not { } userId) return Results.Unauthorized();

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var account = await connection.QuerySingleOrDefaultAsync<UserAccount>(new CommandDefinition(
            "SELECT * FROM security.user_accounts WHERE id=@Id FOR UPDATE", new { Id = userId }, transaction: transaction, cancellationToken: cancellationToken));
        if (account is null) return Results.Unauthorized();
        if (passwordHasher.VerifyHashedPassword(account, account.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
            return Results.BadRequest(new { message = "La contraseña actual no es correcta." });

        var hash = passwordHasher.HashPassword(account, newPassword);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE security.user_accounts SET password_hash=@Hash,must_change_password=false,updated_at=now() WHERE id=@Id",
            new { Hash = hash, Id = userId }, transaction: transaction, cancellationToken: cancellationToken));
        var sessionId=Guid.Parse(context.User.FindFirstValue("session_id")!);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE security.recovery_challenges SET consumed_at=now() WHERE user_account_id=@Id AND consumed_at IS NULL",
            new { Id = userId }, transaction, cancellationToken: cancellationToken));
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE security.user_sessions SET revoked_at=now() WHERE user_account_id=@Id AND id<>@SessionId AND revoked_at IS NULL",
            new { Id = userId, SessionId = sessionId }, transaction, cancellationToken: cancellationToken));
        await audit.WriteAsync("UserAccount.PasswordChanged", "UserAccount", userId, transaction: transaction, cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListAccountsAsync(CurrentUser currentUser, Database database, CancellationToken cancellationToken)
    {
        if (!string.Equals(currentUser.AccountType, "SystemAdministrator", StringComparison.Ordinal))
            return Results.Forbid();

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<AccountSummary>(new CommandDefinition("""
            SELECT id,username,display_name,account_type,is_active,must_change_password,last_login_at,created_at,updated_at
            FROM security.user_accounts
            ORDER BY CASE account_type WHEN 'SystemAdministrator' THEN 0 ELSE 1 END, username
            """, cancellationToken: cancellationToken));
        return Results.Ok(rows);
    }

    private static async Task<IResult> SetAccountActiveAsync(
        Guid id,
        SetAccountActiveRequest request,
        CurrentUser currentUser,
        Database database,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(currentUser.AccountType, "SystemAdministrator", StringComparison.Ordinal))
            return Results.Forbid();
        if (currentUser.UserId == id)
            return Results.BadRequest(new { message = "No puede desactivar su propia cuenta desde esta operación." });
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Results.BadRequest(new { message = "Debe indicar el motivo del cambio." });

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var target = await connection.QuerySingleOrDefaultAsync<AccountSummary>(new CommandDefinition("""
            SELECT id,username,display_name,account_type,is_active,must_change_password,last_login_at,created_at,updated_at
            FROM security.user_accounts WHERE id=@Id
            """, new { Id = id }, cancellationToken: cancellationToken));
        if (target is null) return Results.NotFound();
        if (!string.Equals(target.AccountType, "DeveloperAdministrator", StringComparison.Ordinal))
            return Results.BadRequest(new { message = "Solo la cuenta visible de soporte técnico puede habilitarse o deshabilitarse aquí." });

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE security.user_accounts SET is_active=@IsActive,updated_at=now() WHERE id=@Id;
            UPDATE security.user_sessions SET revoked_at=now()
            WHERE user_account_id=@Id AND revoked_at IS NULL AND @IsActive=false;
            UPDATE security.recovery_challenges SET consumed_at=now()
            WHERE user_account_id=@Id AND consumed_at IS NULL AND @IsActive=false;
            """, new { Id = id, request.IsActive }, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            request.IsActive ? "UserAccount.Enabled" : "UserAccount.Disabled",
            "UserAccount", id, reason: request.Reason.Trim(),
            details: new { target.Username, target.AccountType }, cancellationToken: cancellationToken);
        return Results.NoContent();
    }

    private static Task<int> RecordAttemptAsync(Npgsql.NpgsqlConnection connection, string username, bool succeeded, string? ip, string? reason, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO security.login_attempts(id,username,succeeded,ip_address,failure_reason) VALUES (@Id,@Username,@Succeeded,@Ip,@Reason)",
            new { Id = Guid.NewGuid(), Username = username, Succeeded = succeeded, Ip = ip, Reason = reason }, cancellationToken: ct));
}
