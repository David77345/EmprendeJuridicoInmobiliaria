using Emprendemos.Services;
using Microsoft.Extensions.Options;

namespace Emprendemos.Tests;

public sealed class RecoveryValidationTests
{
    [Theory]
    [InlineData(" User@Example.com ","user@example.com")]
    [InlineData("Name <user@example.com>",null)]
    [InlineData("user@example.com\r\nother@example.com",null)]
    [InlineData("not-an-email",null)]
    [InlineData("",null)]
    public void OnlyPlainMailboxAddressesCanBeRegistered(string input,string? expected)
        =>Assert.Equal(expected,RecoveryService.NormalizeEmail(input));

    [Fact]
    public void SmtpRequiresExplicitConfigurationAndTls()
    {
        var settings=new SmtpOptions();var sender=new SmtpRecoveryEmailSender(Options.Create(settings));
        Assert.False(sender.IsAvailable);
        settings.Enabled=true;settings.Host="smtp.example.invalid";settings.Username="user@example.invalid";
        settings.FromAddress="user@example.invalid";settings.PasswordBase64=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        settings.Security="None";Assert.False(sender.IsAvailable);
        settings.Security="StartTls";Assert.True(sender.IsAvailable);
        settings.Security="SslOnConnect";Assert.True(sender.IsAvailable);
    }
}
