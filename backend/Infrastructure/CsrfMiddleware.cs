using System.Security.Cryptography;

namespace Emprendemos.Infrastructure;

public sealed class CsrfMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS", "TRACE" };

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true && !SafeMethods.Contains(context.Request.Method))
        {
            var cookie = context.Request.Cookies["XSRF-TOKEN"];
            var header = context.Request.Headers["X-CSRF-TOKEN"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(cookie) || string.IsNullOrWhiteSpace(header) || !FixedEquals(cookie, header))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new { message = "Token antifalsificación inválido o ausente." });
                return;
            }
        }

        await next(context);
    }

    public static string IssueToken(HttpContext context)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        context.Response.Cookies.Append("XSRF-TOKEN", token, new CookieOptions
        {
            HttpOnly = false,
            SameSite = SameSiteMode.Strict,
            Secure = context.Request.IsHttps,
            Path = "/",
            MaxAge = TimeSpan.FromHours(8)
        });
        return token;
    }

    private static bool FixedEquals(string left, string right)
    {
        var a = System.Text.Encoding.UTF8.GetBytes(left);
        var b = System.Text.Encoding.UTF8.GetBytes(right);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
