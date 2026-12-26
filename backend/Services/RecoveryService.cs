using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Emprendemos.Domain;
using Emprendemos.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace Emprendemos.Services;

public sealed record RecoveryResult(bool Success,int Status,string Message,Guid? ChallengeId=null,DateTime? ExpiresAt=null);
public sealed record LocalRecoveryTicket(string Username,string Ticket,DateTime ExpiresAt);

public sealed class RecoveryService(Database database,IPasswordHasher<UserAccount> passwordHasher,
    IRecoveryEmailSender sender,RecoveryEmailQueue emails,AuditService audit)
{
    public const string RequestMessage="Si los datos corresponden a una cuenta activa con correo verificado, recibirás un código. Revisa también la carpeta de spam.";
    public const string InvalidCodeMessage="El código no es válido, venció o ya fue utilizado. Solicita uno nuevo.";
    private sealed record Challenge(Guid Id,Guid UserAccountId,string Purpose,string CodeHash,DateTime ExpiresAt,DateTime? ConsumedAt,int Attempts,string? DestinationEmail);
    private const string ChallengeSql="SELECT id,user_account_id,purpose,code_hash,expires_at,consumed_at,attempts,destination_email FROM security.recovery_challenges WHERE id=@Id";

    public static string? NormalizeEmail(string? input)
    {
        var value=input?.Trim();
        if(string.IsNullOrWhiteSpace(value)||value.Length>254||value.Contains('\r')||value.Contains('\n'))return null;
        return MailAddress.TryCreate(value,out var parsed)&&string.IsNullOrEmpty(parsed.DisplayName)
            &&parsed.Address.Equals(value,StringComparison.OrdinalIgnoreCase)&&value.Contains('@')
            ?parsed.Address.ToLowerInvariant():null;
    }

    public async Task<object> SettingsAsync(Guid userId,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        var row=await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("SELECT recovery_email,verified_at FROM security.account_recovery WHERE user_account_id=@Id",new{Id=userId},cancellationToken:ct));
        var delivery=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT delivery_status FROM security.recovery_challenges WHERE user_account_id=@Id AND purpose='VerifyEmail' ORDER BY created_at DESC LIMIT 1",new{Id=userId},cancellationToken:ct));
        return new{emailDeliveryAvailable=sender.IsAvailable,recoveryEmail=row?.verified_at is null?null:(string?)row.recovery_email,verifiedAt=(DateTime?)row?.verified_at,lastVerificationDeliveryStatus=delivery};
    }

    public async Task<RecoveryResult> BeginEmailVerificationAsync(Guid userId,string? email,string? currentPassword,CancellationToken ct)
    {
        var normalized=NormalizeEmail(email);
        if(normalized is null)return new(false,400,"Indica un correo válido.");
        if(!sender.IsAvailable)return new(false,503,"Configura primero Gmail con CONFIGURAR_CORREO.ps1 en este equipo.");
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var account=await GetAccountAsync(connection,tx,userId,ct);
        if(account is null||!account.IsActive)return new(false,401,"Debe iniciar sesión nuevamente.");
        if(!PasswordMatches(account,currentPassword))return new(false,400,"La contraseña actual no es correcta.");
        if(await IsThrottledAsync(connection,tx,userId,"VerifyEmail",ct))return new(false,429,"Espera un minuto antes de solicitar otro código.");
        var challengeId=Guid.NewGuid();var code=NewEmailCode();
        var expiry=await InsertChallengeAsync(connection,tx,challengeId,userId,"VerifyEmail",normalized,code,ct);
        await audit.WriteAsync("Recovery.EmailVerificationRequested","UserAccount",userId,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        if(!emails.Enqueue(CodeEmail(account.Username,normalized,challengeId,code,true)))
        {
            await InvalidateAsync(challengeId,ct);
            return new(false,503,"El servicio de correo está ocupado. Intenta nuevamente en un minuto.");
        }
        return new(true,200,"Solicitud registrada. Introduce el código enviado al correo para verificarlo.",challengeId,expiry);
    }

    public async Task<RecoveryResult> VerifyEmailAsync(Guid userId,Guid challengeId,string? code,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var account=await GetAccountAsync(connection,tx,userId,ct);
        if(account is null||!account.IsActive)return new(false,401,"Debe iniciar sesión nuevamente.");
        var challenge=await connection.QuerySingleOrDefaultAsync<Challenge>(new CommandDefinition(ChallengeSql+" FOR UPDATE",new{Id=challengeId},tx,cancellationToken:ct));
        if(challenge is null||challenge.UserAccountId!=userId||challenge.Purpose!="VerifyEmail")return Invalid();
        if(!await ValidateCodeAsync(connection,tx,challenge,code,ct)){await tx.CommitAsync(ct);return Invalid();}
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO security.account_recovery(user_account_id,recovery_email,verified_at)
            VALUES(@Id,@Email,now()) ON CONFLICT(user_account_id)
            DO UPDATE SET recovery_email=excluded.recovery_email,verified_at=now(),updated_at=now()
            """,new{Id=userId,Email=challenge.DestinationEmail},tx,cancellationToken:ct));
        await ConsumeAllAsync(connection,tx,userId,ct);
        await audit.WriteAsync("Recovery.EmailVerified","UserAccount",userId,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return new(true,200,"Correo verificado. Ya puedes usarlo para recuperar el acceso.");
    }

    public async Task<RecoveryResult> RemoveEmailAsync(Guid userId,string? currentPassword,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var account=await GetAccountAsync(connection,tx,userId,ct);
        if(account is null||!account.IsActive)return new(false,401,"Debe iniciar sesión nuevamente.");
        if(!PasswordMatches(account,currentPassword))return new(false,400,"La contraseña actual no es correcta.");
        await connection.ExecuteAsync(new CommandDefinition("UPDATE security.account_recovery SET recovery_email=NULL,verified_at=NULL,updated_at=now() WHERE user_account_id=@Id",new{Id=userId},tx,cancellationToken:ct));
        await ConsumeAllAsync(connection,tx,userId,ct);
        await audit.WriteAsync("Recovery.EmailRemoved","UserAccount",userId,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return new(true,200,"Correo de recuperación retirado.");
    }

    public async Task<RecoveryResult> RequestResetAsync(string? identifier,CancellationToken ct)
    {
        var id=Guid.NewGuid();var expiry=DateTime.UtcNow.AddMinutes(10);
        var response=new RecoveryResult(true,200,RequestMessage,id,expiry);
        if(!sender.IsAvailable)return new(false,503,"El envío por correo todavía no está configurado. Usa RECUPERAR_ACCESO.ps1 desde este equipo.");
        var normalized=identifier?.Trim().ToLowerInvariant();
        if(string.IsNullOrWhiteSpace(normalized)||normalized.Length>254)return new(false,400,"Indica tu usuario o correo de recuperación.");
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var accountId=await connection.ExecuteScalarAsync<Guid?>(new CommandDefinition("""
            SELECT u.id FROM security.user_accounts u JOIN security.account_recovery r ON r.user_account_id=u.id
            WHERE u.is_active AND r.verified_at IS NOT NULL
                AND (u.username=@Identifier OR lower(r.recovery_email)=@Identifier)
            """,new{Identifier=normalized},tx,cancellationToken:ct));
        if(accountId is null)return response;
        var account=await GetAccountAsync(connection,tx,accountId.Value,ct);
        if(account is null||!account.IsActive)return response;
        // The account lock serializes reset issuance with password/email changes.
        var email=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT recovery_email FROM security.account_recovery WHERE user_account_id=@Id AND verified_at IS NOT NULL",new{Id=account.Id},tx,cancellationToken:ct));
        if(email is null||await IsThrottledAsync(connection,tx,account.Id,"PasswordReset",ct))return response;
        var code=NewEmailCode();
        expiry=await InsertChallengeAsync(connection,tx,id,account.Id,"PasswordReset",email,code,ct);
        await audit.WriteAsync("Recovery.PasswordResetRequested","UserAccount",account.Id,cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        if(!emails.Enqueue(CodeEmail(account.Username,email,id,code,false)))await InvalidateAsync(id,ct);
        return response with{ExpiresAt=expiry};
    }

    public async Task<LocalRecoveryTicket?> IssueLocalResetAsync(string username,string reason,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>500)throw new ArgumentException("Debe indicar un motivo de hasta 500 caracteres.");
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var account=await connection.QuerySingleOrDefaultAsync<UserAccount>(new CommandDefinition("SELECT * FROM security.user_accounts WHERE username=@Username FOR UPDATE",new{Username=username.Trim().ToLowerInvariant()},tx,cancellationToken:ct));
        if(account is null||!account.IsActive)return null;
        var id=Guid.NewGuid();var code=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        await ConsumeAllAsync(connection,tx,account.Id,ct);
        var expiry=await InsertChallengeAsync(connection,tx,id,account.Id,"LocalReset",null,code,ct);
        await audit.WriteAsync("Recovery.LocalCodeIssued","UserAccount",account.Id,reason:reason,details:new{Method="LocalConsole"},cancellationToken:ct,transaction:tx);
        await tx.CommitAsync(ct);
        return new(account.Username,$"{id:N}.{code}",expiry);
    }

    public async Task<RecoveryResult> ResetPasswordAsync(Guid challengeId,string? code,string? newPassword,string? confirmation,CancellationToken ct)
    {
        if(string.IsNullOrEmpty(newPassword)||newPassword.Length is <12 or >256)return new(false,400,"La nueva contraseña debe tener entre 12 y 256 caracteres.");
        if(newPassword!=confirmation)return new(false,400,"Las contraseñas nuevas no coinciden.");
        await using var connection=await database.OpenConnectionAsync(ct);
        await using var tx=await connection.BeginTransactionAsync(ct);
        var accountId=await connection.ExecuteScalarAsync<Guid?>(new CommandDefinition("SELECT user_account_id FROM security.recovery_challenges WHERE id=@Id",new{Id=challengeId},tx,cancellationToken:ct));
        if(accountId is null)return Invalid();
        var account=await GetAccountAsync(connection,tx,accountId.Value,ct);
        if(account is null||!account.IsActive)return Invalid();
        var challenge=await connection.QuerySingleOrDefaultAsync<Challenge>(new CommandDefinition(ChallengeSql+" FOR UPDATE",new{Id=challengeId},tx,cancellationToken:ct));
        if(challenge is null||challenge.Purpose is not ("PasswordReset" or "LocalReset"))return Invalid();
        if(!await ValidateCodeAsync(connection,tx,challenge,code,ct)){await tx.CommitAsync(ct);return Invalid();}
        if(PasswordMatches(account,newPassword))return new(false,400,"La nueva contraseña debe ser distinta de la anterior.");
        var hash=passwordHasher.HashPassword(account,newPassword);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE security.user_accounts SET password_hash=@Hash,must_change_password=false,
                failed_login_count=0,lockout_end_at=NULL,updated_at=now() WHERE id=@Id;
            UPDATE security.user_sessions SET revoked_at=now() WHERE user_account_id=@Id AND revoked_at IS NULL;
            """,new{Id=account.Id,Hash=hash},tx,cancellationToken:ct));
        await ConsumeAllAsync(connection,tx,account.Id,ct);
        await audit.WriteAsync("Recovery.PasswordResetCompleted","UserAccount",account.Id,details:new{Method=challenge.Purpose},cancellationToken:ct,transaction:tx);
        var email=await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT recovery_email FROM security.account_recovery WHERE user_account_id=@Id AND verified_at IS NOT NULL",new{Id=account.Id},tx,cancellationToken:ct));
        await tx.CommitAsync(ct);
        if(sender.IsAvailable&&email is not null)emails.Enqueue(new(email,"Contraseña actualizada en Gestor Emprendemos",$"Se cambió la contraseña del usuario {account.Username}. Todas sus sesiones anteriores se cerraron. Si no realizaste este cambio, revisa el acceso al equipo con la persona administradora."));
        return new(true,200,"Contraseña actualizada. Inicia sesión con tu usuario y la nueva contraseña.");
    }

    public async Task<RecoveryResult> ResetPasswordByIdentifierAsync(string? identifier,string? code,string? newPassword,string? confirmation,CancellationToken ct)
    {
        var normalized=identifier?.Trim().ToLowerInvariant();
        if(string.IsNullOrWhiteSpace(normalized)||normalized.Length>254)return Invalid();
        await using var connection=await database.OpenConnectionAsync(ct);
        var id=await connection.ExecuteScalarAsync<Guid?>(new CommandDefinition("""
            SELECT c.id FROM security.recovery_challenges c
            JOIN security.user_accounts u ON u.id=c.user_account_id
            JOIN security.account_recovery r ON r.user_account_id=u.id
            WHERE c.purpose='PasswordReset' AND c.consumed_at IS NULL
                AND r.verified_at IS NOT NULL AND u.is_active
                AND (u.username=@Identifier OR lower(r.recovery_email)=@Identifier)
            ORDER BY c.created_at DESC LIMIT 1
            """,new{Identifier=normalized},cancellationToken:ct));
        return id is null?Invalid():await ResetPasswordAsync(id.Value,code,newPassword,confirmation,ct);
    }

    private static Task<UserAccount?> GetAccountAsync(NpgsqlConnection connection,NpgsqlTransaction tx,Guid id,CancellationToken ct)
        =>connection.QuerySingleOrDefaultAsync<UserAccount>(new CommandDefinition("SELECT * FROM security.user_accounts WHERE id=@Id FOR UPDATE",new{Id=id},tx,cancellationToken:ct));
    private bool PasswordMatches(UserAccount account,string? password)=>!string.IsNullOrEmpty(password)
        &&password.Length<=256&&passwordHasher.VerifyHashedPassword(account,account.PasswordHash,password)!=PasswordVerificationResult.Failed;
    private static string NewEmailCode()=>RandomNumberGenerator.GetInt32(100_000_000).ToString("D8",System.Globalization.CultureInfo.InvariantCulture);
    private static byte[] CodeHash(Guid id,string code)=>SHA256.HashData(Encoding.UTF8.GetBytes($"{id:N}:{code.Trim().ToUpperInvariant()}"));
    private static RecoveryResult Invalid()=>new(false,400,InvalidCodeMessage);
    private static RecoveryEmailMessage CodeEmail(string username,string email,Guid id,string code,bool verification)
        =>new(email,verification?"Verifica tu correo de recuperación":"Código para recuperar Gestor Emprendemos",
            $"Usuario: {username}\nCódigo: {code}\nVálido durante 10 minutos y para un solo uso.\n"+
            (verification?"Introduce el código en Configuración para verificar este correo.":"Introduce el código en la pantalla de recuperación desde el equipo donde está instalado el programa.")+
            $"\nReferencia de solicitud: {id:D}\nSi no solicitaste este mensaje, puedes ignorarlo.",id);
    private static Task<bool> IsThrottledAsync(NpgsqlConnection connection,NpgsqlTransaction tx,Guid userId,string purpose,CancellationToken ct)
        =>connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM security.recovery_challenges WHERE user_account_id=@UserId AND purpose=@Purpose AND created_at>now()-interval '1 minute')",new{UserId=userId,Purpose=purpose},tx,cancellationToken:ct));
    private static async Task<DateTime> InsertChallengeAsync(NpgsqlConnection connection,NpgsqlTransaction tx,Guid id,Guid userId,string purpose,string? email,string code,CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("UPDATE security.recovery_challenges SET consumed_at=now() WHERE user_account_id=@UserId AND purpose=@Purpose AND consumed_at IS NULL",new{UserId=userId,Purpose=purpose},tx,cancellationToken:ct));
        return await connection.ExecuteScalarAsync<DateTime>(new CommandDefinition("""
            INSERT INTO security.recovery_challenges(id,user_account_id,purpose,code_hash,destination_email,expires_at,delivery_status)
            VALUES(@Id,@UserId,@Purpose,@Hash,@Email,now()+interval '10 minutes',@Delivery) RETURNING expires_at
            """,new{Id=id,UserId=userId,Purpose=purpose,Hash=Convert.ToHexString(CodeHash(id,code)),Email=email,Delivery=email is null?"NotRequired":"Pending"},tx,cancellationToken:ct));
    }
    private async Task<bool> ValidateCodeAsync(NpgsqlConnection connection,NpgsqlTransaction tx,Challenge challenge,string? code,CancellationToken ct)
    {
        var usable=await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT consumed_at IS NULL AND expires_at>now() AND attempts<5 FROM security.recovery_challenges WHERE id=@Id",new{challenge.Id},tx,cancellationToken:ct));
        if(!usable)return false;
        var match=code is not null&&code.Length<=128&&CryptographicOperations.FixedTimeEquals(Convert.FromHexString(challenge.CodeHash),CodeHash(challenge.Id,code));
        if(match)return true;
        await connection.ExecuteAsync(new CommandDefinition("UPDATE security.recovery_challenges SET attempts=attempts+1,consumed_at=CASE WHEN attempts+1>=5 THEN now() ELSE consumed_at END WHERE id=@Id",new{challenge.Id},tx,cancellationToken:ct));
        await audit.WriteAsync("Recovery.CodeRejected","RecoveryChallenge",challenge.Id,outcome:"Failure",cancellationToken:ct,transaction:tx);
        return false;
    }
    private static Task<int> ConsumeAllAsync(NpgsqlConnection connection,NpgsqlTransaction tx,Guid userId,CancellationToken ct)
        =>connection.ExecuteAsync(new CommandDefinition("UPDATE security.recovery_challenges SET consumed_at=now() WHERE user_account_id=@Id AND consumed_at IS NULL",new{Id=userId},tx,cancellationToken:ct));
    private async Task InvalidateAsync(Guid id,CancellationToken ct)
    {
        await using var connection=await database.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("UPDATE security.recovery_challenges SET consumed_at=now(),delivery_status='Failed' WHERE id=@Id",new{Id=id},cancellationToken:ct));
    }
}
