using System.Threading.Channels;
using Dapper;
using Emprendemos.Infrastructure;
using MailKit.Security;
using MailKit;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Emprendemos.Services;

public sealed class SmtpOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Username { get; set; } = "";
    public string PasswordBase64 { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string Security { get; set; } = "StartTls";
}

public sealed record RecoveryEmailMessage(string Recipient,string Subject,string Body,Guid? ChallengeId=null);

public interface IRecoveryEmailSender
{
    bool IsAvailable { get; }
    Task SendAsync(RecoveryEmailMessage message,CancellationToken ct);
}

public sealed class SmtpRecoveryEmailSender(IOptions<SmtpOptions> options) : IRecoveryEmailSender
{
    private SmtpOptions Settings => options.Value;
    public bool IsAvailable => Settings.Enabled && !string.IsNullOrWhiteSpace(Settings.Host)
        && Settings.Port is >0 and <=65535 && !string.IsNullOrWhiteSpace(Settings.Username)
        && !string.IsNullOrWhiteSpace(Settings.PasswordBase64)
        && RecoveryService.NormalizeEmail(Settings.FromAddress) is not null
        && Settings.Security is "StartTls" or "SslOnConnect";

    public async Task SendAsync(RecoveryEmailMessage message,CancellationToken ct)
    {
        if(!IsAvailable)throw new InvalidOperationException("El correo de recuperación no está configurado.");
        var mail=new MimeMessage();
        mail.From.Add(new MailboxAddress("Gestor Emprendemos",Settings.FromAddress));
        mail.To.Add(MailboxAddress.Parse(message.Recipient));
        mail.Subject=message.Subject;
        mail.Body=new TextPart("plain"){Text=message.Body};
        using var client=new MailKit.Net.Smtp.SmtpClient{Timeout=15000};
        var security=Settings.Security=="SslOnConnect"?SecureSocketOptions.SslOnConnect:SecureSocketOptions.StartTls;
        await client.ConnectAsync(Settings.Host,Settings.Port,security,ct);
        var password=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Settings.PasswordBase64));
        await client.AuthenticateAsync(Settings.Username,password,ct);
        await client.SendAsync(mail,ct);
        await client.DisconnectAsync(true,ct);
    }
}

public sealed class RecoveryEmailQueue
{
    private readonly Channel<RecoveryEmailMessage> _messages=Channel.CreateBounded<RecoveryEmailMessage>(128);
    public bool Enqueue(RecoveryEmailMessage message)=>_messages.Writer.TryWrite(message);
    public IAsyncEnumerable<RecoveryEmailMessage> ReadAsync(CancellationToken ct)=>_messages.Reader.ReadAllAsync(ct);
}

public sealed class RecoveryEmailDispatcher(
    RecoveryEmailQueue queue,IRecoveryEmailSender sender,IServiceScopeFactory scopes,
    ILogger<RecoveryEmailDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach(var message in queue.ReadAsync(stoppingToken))
        {
            try
            {
                using var scope=scopes.CreateScope();
                var database=scope.ServiceProvider.GetRequiredService<Database>();
                await using var connection=await database.OpenConnectionAsync(stoppingToken);
                if(message.ChallengeId is { } challengeId)
                {
                    var valid=await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                        SELECT EXISTS(SELECT 1 FROM security.recovery_challenges c
                        JOIN security.user_accounts u ON u.id=c.user_account_id
                        WHERE c.id=@Id AND c.consumed_at IS NULL AND c.expires_at>now() AND u.is_active)
                        """,new{Id=challengeId},cancellationToken:stoppingToken));
                    if(!valid)continue;
                }
                await sender.SendAsync(message,stoppingToken);
                if(message.ChallengeId is not null)
                    await connection.ExecuteAsync(new CommandDefinition("UPDATE security.recovery_challenges SET delivery_status='Sent' WHERE id=@Id",new{Id=message.ChallengeId},cancellationToken:stoppingToken));
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception ex)
            {
                // SMTP exceptions can contain addresses. Never log their messages or the email body.
                logger.LogWarning("Falló el envío de recuperación. Tipo: {ErrorType}",ex.GetType().Name);
                if(message.ChallengeId is not null)
                {
                    try
                    {
                        using var scope=scopes.CreateScope();
                        var database=scope.ServiceProvider.GetRequiredService<Database>();
                        await using var connection=await database.OpenConnectionAsync(stoppingToken);
                        await connection.ExecuteAsync(new CommandDefinition("UPDATE security.recovery_challenges SET delivery_status='Failed',consumed_at=COALESCE(consumed_at,now()) WHERE id=@Id",new{Id=message.ChallengeId},cancellationToken:stoppingToken));
                        await scope.ServiceProvider.GetRequiredService<AuditService>().WriteAsync("Recovery.EmailDeliveryFailed","RecoveryChallenge",message.ChallengeId,outcome:"Failure",cancellationToken:stoppingToken);
                    }
                    catch(Exception){logger.LogWarning("No se pudo registrar el fallo de entrega del correo.");}
                }
            }
        }
    }
}
