using System.Threading.Channels;
using Emprendemos.Services;

namespace Emprendemos.Tests;

public sealed class FakeRecoveryEmailSender : IRecoveryEmailSender
{
    public bool IsAvailable { get; set; }
    public bool FailDelivery { get; set; }
    private readonly Channel<RecoveryEmailMessage> _messages=Channel.CreateUnbounded<RecoveryEmailMessage>();
    public Task SendAsync(RecoveryEmailMessage message,CancellationToken ct)
    {
        if(FailDelivery)throw new InvalidOperationException("Simulated SMTP failure");
        _messages.Writer.TryWrite(message);
        return Task.CompletedTask;
    }
    public async Task<RecoveryEmailMessage> NextAsync(Guid? challengeId=null)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while(true)
        {
            var message=await _messages.Reader.ReadAsync(timeout.Token);
            if(message.ChallengeId==challengeId)return message;
        }
    }
}
