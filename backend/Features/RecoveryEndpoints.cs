using System.Diagnostics;
using Emprendemos.Infrastructure;
using Emprendemos.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Emprendemos.Features;

public static class RecoveryEndpoints
{
    public sealed record EmailRequest(string Email,string CurrentPassword);
    public sealed record VerifyEmailRequest(Guid ChallengeId,string Code);
    public sealed record RemoveEmailRequest(string CurrentPassword);
    public sealed record RequestResetRequest(string Identifier);
    public sealed record ResetPasswordRequest(Guid? ChallengeId,string? Identifier,string Code,string NewPassword,string ConfirmPassword);

    public static IEndpointRouteBuilder MapRecoveryEndpoints(this IEndpointRouteBuilder app)
    {
        var group=app.MapGroup("/api/auth/recovery");
        group.AddEndpointFilter(async(context,next)=>
        {
            context.HttpContext.Response.Headers.CacheControl="no-store";
            return await next(context);
        });
        group.MapGet("/options",(IRecoveryEmailSender sender)=>Results.Ok(new{emailDeliveryAvailable=sender.IsAvailable,localRecoveryAvailable=true})).AllowAnonymous();
        group.MapGet("/settings",async(CurrentUser user,RecoveryService recovery,CancellationToken ct)
            =>Results.Ok(await recovery.SettingsAsync(user.UserId!.Value,ct))).RequireAuthorization();
        group.MapPost("/email",async(EmailRequest request,CurrentUser user,RecoveryService recovery,CancellationToken ct)
            =>Result(await recovery.BeginEmailVerificationAsync(user.UserId!.Value,request.Email,request.CurrentPassword,ct))).RequireAuthorization();
        group.MapPost("/email/verify",async(VerifyEmailRequest request,CurrentUser user,RecoveryService recovery,CancellationToken ct)
            =>Result(await recovery.VerifyEmailAsync(user.UserId!.Value,request.ChallengeId,request.Code,ct))).RequireAuthorization();
        group.MapDelete("/email",async([Microsoft.AspNetCore.Mvc.FromBody]RemoveEmailRequest request,CurrentUser user,RecoveryService recovery,CancellationToken ct)
            =>Result(await recovery.RemoveEmailAsync(user.UserId!.Value,request.CurrentPassword,ct))).RequireAuthorization();
        group.MapPost("/request",RequestAsync).AllowAnonymous().RequireRateLimiting("recovery-request");
        group.MapPost("/reset",ResetAsync).AllowAnonymous().RequireRateLimiting("recovery-reset");
        return app;
    }

    private static IResult Result(RecoveryResult result)=>Results.Json(result,statusCode:result.Status);

    private static async Task<IResult> RequestAsync(RequestResetRequest request,RecoveryService recovery,CancellationToken ct)
    {
        var started=Stopwatch.StartNew();
        try{return Result(await recovery.RequestResetAsync(request.Identifier,ct));}
        finally
        {
            var remaining=TimeSpan.FromMilliseconds(500)-started.Elapsed;
            if(remaining>TimeSpan.Zero)await Task.Delay(remaining,ct);
        }
    }

    private static async Task<IResult> ResetAsync(ResetPasswordRequest request,RecoveryService recovery,HttpContext context,CancellationToken ct)
    {
        var result=request.ChallengeId is { } id
            ?await recovery.ResetPasswordAsync(id,request.Code,request.NewPassword,request.ConfirmPassword,ct)
            :await recovery.ResetPasswordByIdentifierAsync(request.Identifier,request.Code,request.NewPassword,request.ConfirmPassword,ct);
        if(result.Success&&context.User.Identity?.IsAuthenticated==true)
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            context.Response.Cookies.Delete("XSRF-TOKEN");
        }
        return Result(result);
    }
}
