using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using Emprendemos.Services;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Emprendemos.Tests;

public sealed class RecoveryTests : IAsyncLifetime
{
    private readonly ApiFactory _factory=new(){EnableRecoveryEmail=true};
    private HttpClient _admin=null!;
    private HttpClient _public=null!;
    private string UniqueEmail()=>"recovery-"+Guid.NewGuid().ToString("N")+"@example.invalid";
    private static string NewPassword()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    public async Task InitializeAsync(){_admin=await _factory.LoginAsync();_public=_factory.CreateClient();}
    public async Task DisposeAsync(){_admin.Dispose();_public.Dispose();await _factory.DisposeAsync();}
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode,$"HTTP {(int)response.StatusCode}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static string Code(RecoveryEmailMessage mail)
    {
        var code=Regex.Match(mail.Body,@"Código: ([0-9]{8})").Groups[1].Value;
        Assert.Equal(8,code.Length);return code;
    }
    private async Task<(Guid Id,string Code)> BeginAsync(HttpClient client,string email,string password)
    {
        var result=await JsonAsync(await client.PostAsJsonAsync("/api/auth/recovery/email",new{email,currentPassword=password}));
        var id=result.GetProperty("challengeId").GetGuid();
        var mail=await _factory.Mail.NextAsync(id);
        return(id,Code(mail));
    }
    private async Task<string> EnrollAsync()
    {
        var email=UniqueEmail();var challenge=await BeginAsync(_admin,email,_factory.Password);
        (await _admin.PostAsJsonAsync("/api/auth/recovery/email/verify",new{challengeId=challenge.Id,code=challenge.Code})).EnsureSuccessStatusCode();
        return email;
    }
    private async Task<(Guid Id,string Code)> RequestAsync(string identifier)
    {
        var result=await JsonAsync(await _public.PostAsJsonAsync("/api/auth/recovery/request",new{identifier}));
        var id=result.GetProperty("challengeId").GetGuid();return(id,Code(await _factory.Mail.NextAsync(id)));
    }
    private Task<HttpResponseMessage> ResetAsync(Guid id,string code,string? password=null)
    {
        password??=NewPassword();return _public.PostAsJsonAsync("/api/auth/recovery/reset",new{challengeId=id,code,newPassword=password,confirmPassword=password});
    }
    private static async Task<NpgsqlConnection> DatabaseAsync()
    {
        var text=Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION")!;
        Assert.EndsWith("_tests",new NpgsqlConnectionStringBuilder(text).Database);
        var connection=new NpgsqlConnection(text);await connection.OpenAsync();return connection;
    }

    [Fact]
    public async Task EmailRequiresCurrentPasswordAndVerification()
    {
        var email=UniqueEmail();
        Assert.Equal(HttpStatusCode.Unauthorized,(await _public.PostAsJsonAsync("/api/auth/recovery/email",new{email,currentPassword=_factory.Password})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await _admin.PostAsJsonAsync("/api/auth/recovery/email",new{email,currentPassword=NewPassword()})).StatusCode);
        var challenge=await BeginAsync(_admin,email,_factory.Password);
        var settings=await _admin.GetFromJsonAsync<JsonElement>("/api/auth/recovery/settings");
        Assert.Equal(JsonValueKind.Null,settings.GetProperty("recoveryEmail").ValueKind);
        (await _admin.PostAsJsonAsync("/api/auth/recovery/email/verify",new{challengeId=challenge.Id,code=challenge.Code})).EnsureSuccessStatusCode();
        settings=await _admin.GetFromJsonAsync<JsonElement>("/api/auth/recovery/settings");Assert.Equal(email,settings.GetProperty("recoveryEmail").GetString());
        Assert.Equal(HttpStatusCode.BadRequest,(await _admin.PostAsJsonAsync("/api/auth/recovery/email/verify",new{challengeId=challenge.Id,code=challenge.Code})).StatusCode);
    }

    [Fact]
    public async Task VerificationCodeCannotResetPasswordOrVerifyAnotherAccount()
    {
        var challenge=await BeginAsync(_admin,UniqueEmail(),_factory.Password);
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
        using var support=await _factory.LoginAsync(support:true);
        Assert.Equal(HttpStatusCode.BadRequest,(await support.PostAsJsonAsync("/api/auth/recovery/email/verify",new{challengeId=challenge.Id,code=challenge.Code})).StatusCode);
        (await _admin.PostAsJsonAsync("/api/auth/recovery/email/verify",new{challengeId=challenge.Id,code=challenge.Code})).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ResetRequestsGiveSameMessageForKnownAndUnknownAccounts()
    {
        var email=await EnrollAsync();
        var known=await JsonAsync(await _public.PostAsJsonAsync("/api/auth/recovery/request",new{identifier=email}));
        var unknown=await JsonAsync(await _public.PostAsJsonAsync("/api/auth/recovery/request",new{identifier=UniqueEmail()}));
        Assert.Equal(known.GetProperty("message").GetString(),unknown.GetProperty("message").GetString());
        Assert.Equal(known.EnumerateObject().Select(x=>x.Name),unknown.EnumerateObject().Select(x=>x.Name));
        var id=known.GetProperty("challengeId").GetGuid();var code=Code(await _factory.Mail.NextAsync(id));
        Assert.DoesNotContain(code,known.GetRawText());
        await using var database=await DatabaseAsync();
        var stored=await database.ExecuteScalarAsync<string>("SELECT code_hash FROM security.recovery_challenges WHERE id=@Id",new{Id=id});
        Assert.Equal(64,stored.Length);Assert.NotEqual(code,stored);
    }

    [Fact]
    public async Task EmailCodeResetsPasswordOnceAndRevokesEverySession()
    {
        var email=await EnrollAsync();using var other=await _factory.LoginAsync();
        var challenge=await RequestAsync(email);var password=NewPassword();
        var response=await _public.PostAsJsonAsync("/api/auth/recovery/reset",new{identifier=email,code=challenge.Code,newPassword=password,confirmPassword=password});
        response.EnsureSuccessStatusCode();
        Assert.DoesNotContain(password,await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized,(await _admin.GetAsync("/api/contracts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await other.GetAsync("/api/contracts")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
        using var login=_factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await login.PostAsJsonAsync("/api/auth/login",new{username=_factory.Username,password=_factory.Password})).StatusCode);
        (await login.PostAsJsonAsync("/api/auth/login",new{username=_factory.Username,password})).EnsureSuccessStatusCode();
        var notice=await _factory.Mail.NextAsync();Assert.DoesNotContain(password,notice.Body);
        Assert.Equal(HttpStatusCode.Unauthorized,(await _public.GetAsync("/api/contracts")).StatusCode);
    }

    [Fact]
    public async Task ExpiredCodeDoesNotChangePassword()
    {
        var email=await EnrollAsync();var challenge=await RequestAsync(email);
        await using(var database=await DatabaseAsync())
            await database.ExecuteAsync("UPDATE security.recovery_challenges SET created_at=now()-interval '20 minutes',expires_at=now()-interval '10 minutes' WHERE id=@Id",new{Id=challenge.Id});
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
        using var login=await _factory.LoginAsync();
        Assert.Equal(HttpStatusCode.OK,(await login.GetAsync("/api/contracts")).StatusCode);
    }

    [Fact]
    public async Task FiveWrongAttemptsInvalidateOnlyTheCode()
    {
        var email=await EnrollAsync();var challenge=await RequestAsync(email);
        var wrong=(challenge.Code[0]=='0'?'1':'0')+challenge.Code[1..];
        for(var n=0;n<5;n++)Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
        await using var database=await DatabaseAsync();
        Assert.Equal(5,await database.ExecuteScalarAsync<int>("SELECT attempts FROM security.recovery_challenges WHERE id=@Id",new{Id=challenge.Id}));
        using var login=await _factory.LoginAsync();
    }

    [Fact]
    public async Task PasswordChangeInvalidatesOutstandingRecoveryCodes()
    {
        var email=await EnrollAsync();var challenge=await RequestAsync(email);
        (await _admin.PostAsJsonAsync("/api/auth/change-password",new{currentPassword=_factory.Password,newPassword=NewPassword()})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
    }

    [Fact]
    public async Task NewResetInvalidatesPreviousCode()
    {
        var email=await EnrollAsync();var first=await RequestAsync(email);
        await using(var database=await DatabaseAsync())
            await database.ExecuteAsync("UPDATE security.recovery_challenges SET created_at=now()-interval '2 minutes' WHERE id=@Id",new{Id=first.Id});
        var second=await RequestAsync(email);
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(first.Id,first.Code)).StatusCode);
        (await ResetAsync(second.Id,second.Code)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ResendsAreThrottledWithoutInvalidatingDeliveredCode()
    {
        var email=await EnrollAsync();var first=await RequestAsync(email);
        (await _public.PostAsJsonAsync("/api/auth/recovery/request",new{identifier=email})).EnsureSuccessStatusCode();
        var password=NewPassword();
        (await _public.PostAsJsonAsync("/api/auth/recovery/reset",new{identifier=email,code=first.Code,newPassword=password,confirmPassword=password})).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task EmailRemovalRevokesRecoveryAndRequiresPassword()
    {
        await EnrollAsync();var challenge=await RequestAsync(_factory.Username);
        using var invalid=new HttpRequestMessage(HttpMethod.Delete,"/api/auth/recovery/email"){Content=JsonContent.Create(new{currentPassword=NewPassword()})};
        Assert.Equal(HttpStatusCode.BadRequest,(await _admin.SendAsync(invalid)).StatusCode);
        using var valid=new HttpRequestMessage(HttpMethod.Delete,"/api/auth/recovery/email"){Content=JsonContent.Create(new{currentPassword=_factory.Password})};
        (await _admin.SendAsync(valid)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
        var settings=await _admin.GetFromJsonAsync<JsonElement>("/api/auth/recovery/settings");Assert.Equal(JsonValueKind.Null,settings.GetProperty("recoveryEmail").ValueKind);
    }

    [Fact]
    public async Task LocalRecoveryWorksWithoutSmtpAndHasNoPublicIssuanceEndpoint()
    {
        _factory.Mail.IsAvailable=false;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await _public.PostAsJsonAsync("/api/auth/recovery/request",new{identifier=_factory.Username})).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await _public.PostAsJsonAsync("/api/auth/recovery/local-code",new{username=_factory.Username})).StatusCode);
        using var scope=_factory.Services.CreateScope();
        var ticket=await scope.ServiceProvider.GetRequiredService<RecoveryService>().IssueLocalResetAsync(_factory.Username,"Prueba autorizada",CancellationToken.None);
        Assert.NotNull(ticket);
        var parts=ticket.Ticket.Split('.');
        (await ResetAsync(Guid.Parse(parts[0]),parts[1])).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(Guid.Parse(parts[0]),parts[1])).StatusCode);
    }

    [Fact]
    public async Task RecoveryDoesNotReactivateDisabledSupportAccount()
    {
        using var support=await _factory.LoginAsync(support:true);var email=UniqueEmail();
        var enrollment=await BeginAsync(support,email,_factory.SupportPassword);
        (await support.PostAsJsonAsync("/api/auth/recovery/email/verify",new{challengeId=enrollment.Id,code=enrollment.Code})).EnsureSuccessStatusCode();
        var challenge=await RequestAsync(email);
        var accounts=await _admin.GetFromJsonAsync<JsonElement>("/api/auth/accounts");
        var id=accounts.EnumerateArray().Single(x=>x.GetProperty("username").GetString()==_factory.SupportUsername).GetProperty("id").GetGuid();
        (await _admin.PutAsJsonAsync($"/api/auth/accounts/{id}/active",new{isActive=false,reason="Prueba"})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
        using var scope=_factory.Services.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<RecoveryService>().IssueLocalResetAsync(_factory.SupportUsername,"Prueba",CancellationToken.None));
        (await _admin.PutAsJsonAsync($"/api/auth/accounts/{id}/active",new{isActive=true,reason="Fin de prueba"})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await ResetAsync(challenge.Id,challenge.Code)).StatusCode);
    }

    [Fact]
    public async Task FailedEmailDeliveryIsVisibleToOwnerAndInvalidatesChallenge()
    {
        _factory.Mail.FailDelivery=true;
        var result=await JsonAsync(await _admin.PostAsJsonAsync("/api/auth/recovery/email",new{email=UniqueEmail(),currentPassword=_factory.Password}));
        var id=result.GetProperty("challengeId").GetGuid();
        await using var database=await DatabaseAsync();
        for(var n=0;n<100;n++)
        {
            if(await database.ExecuteScalarAsync<bool>("SELECT delivery_status='Failed' AND consumed_at IS NOT NULL FROM security.recovery_challenges WHERE id=@Id",new{Id=id}))break;
            await Task.Delay(50);
        }
        Assert.True(await database.ExecuteScalarAsync<bool>("SELECT delivery_status='Failed' AND consumed_at IS NOT NULL FROM security.recovery_challenges WHERE id=@Id",new{Id=id}));
        var settings=await _admin.GetFromJsonAsync<JsonElement>("/api/auth/recovery/settings");Assert.Equal("Failed",settings.GetProperty("lastVerificationDeliveryStatus").GetString());
    }

    [Fact]
    public async Task NewPasswordsRequireConfirmationAndPreserveCodeOnValidationError()
    {
        var email=await EnrollAsync();var challenge=await RequestAsync(email);var password=NewPassword();
        Assert.Equal(HttpStatusCode.BadRequest,(await _public.PostAsJsonAsync("/api/auth/recovery/reset",new{challengeId=challenge.Id,code=challenge.Code,newPassword=password,confirmPassword=NewPassword()})).StatusCode);
        (await ResetAsync(challenge.Id,challenge.Code,password)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task EmailVerificationResendRequiresWaiting()
    {
        var email=UniqueEmail();await BeginAsync(_admin,email,_factory.Password);
        Assert.Equal(HttpStatusCode.TooManyRequests,(await _admin.PostAsJsonAsync("/api/auth/recovery/email",new{email,currentPassword=_factory.Password})).StatusCode);
    }

    [Fact]
    public async Task AVerifiedEmailCannotBeAssignedToAnotherAccount()
    {
        var email=await EnrollAsync();using var support=await _factory.LoginAsync(support:true);
        var challenge=await BeginAsync(support,email.ToUpperInvariant(),_factory.SupportPassword);
        Assert.Equal(HttpStatusCode.Conflict,(await support.PostAsJsonAsync("/api/auth/recovery/email/verify",new{challengeId=challenge.Id,code=challenge.Code})).StatusCode);
        var settings=await support.GetFromJsonAsync<JsonElement>("/api/auth/recovery/settings");
        Assert.Equal(JsonValueKind.Null,settings.GetProperty("recoveryEmail").ValueKind);
    }

    [Fact]
    public async Task ACodeCanOnlyBeConsumedByOneConcurrentReset()
    {
        var email=await EnrollAsync();var challenge=await RequestAsync(email);
        var results=await Task.WhenAll(ResetAsync(challenge.Id,challenge.Code),ResetAsync(challenge.Id,challenge.Code));
        Assert.Single(results.Where(x=>x.IsSuccessStatusCode));
        Assert.Single(results.Where(x=>x.StatusCode==HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task PublicRequestsAreRateLimited()
    {
        for(var n=0;n<10;n++)(await _public.PostAsJsonAsync("/api/auth/recovery/request",new{identifier=UniqueEmail()})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.TooManyRequests,(await _public.PostAsJsonAsync("/api/auth/recovery/request",new{identifier=UniqueEmail()})).StatusCode);
    }
}
