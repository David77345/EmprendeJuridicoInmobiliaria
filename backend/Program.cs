using System.Security.Claims;
using Dapper;
using Emprendemos.Domain;
using Emprendemos.Features;
using Emprendemos.Infrastructure;
using Emprendemos.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Npgsql;

DefaultTypeMap.MatchNamesWithUnderscores = true;
SqlMapper.AddTypeHandler(new DateOnlyTypeHandler());

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("No se configuró ConnectionStrings:Default.");

builder.Services.Configure<Emprendemos.Services.FileOptions>(builder.Configuration.GetSection("Files"));
builder.Services.Configure<ClamAvOptions>(builder.Configuration.GetSection("ClamAv"));
var maxBytes = builder.Configuration.GetValue<long?>("Files:MaxBytes") ?? 52_428_800;
if(maxBytes<=0)throw new InvalidOperationException("Files:MaxBytes debe ser mayor que cero.");
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxBytes + 1_048_576);
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = maxBytes + 1_048_576;
    options.ValueLengthLimit = 1_048_576;
    options.MultipartHeadersLengthLimit = 32_768;
});

builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<Database>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddSingleton<IPasswordHasher<UserAccount>, PasswordHasher<UserAccount>>();
builder.Services.AddScoped<MigrationRunner>();
builder.Services.AddScoped<DbInitializer>();
builder.Services.AddSingleton<ClamAvScanner>();
builder.Services.AddSingleton<FileStorageService>();
builder.Services.AddProblemDetails();
builder.Services.AddCors(options => options.AddPolicy("development", policy => policy
    .WithOrigins("http://127.0.0.1:5173", "http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "emprendemos.session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Cookie.Path = "/";
        options.SlidingExpiration = false;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return context.Response.WriteAsJsonAsync(new { message = "Debe iniciar sesión." });
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return context.Response.WriteAsJsonAsync(new { message = "Acceso denegado." });
        };
        options.Events.OnValidatePrincipal = async context =>
        {
            var sessionClaim = context.Principal?.FindFirstValue("session_id");
            if (!Guid.TryParse(sessionClaim, out var sessionId))
            {
                context.RejectPrincipal();
                return;
            }
            var database = context.HttpContext.RequestServices.GetRequiredService<Database>();
            await using var connection = await database.OpenConnectionAsync(context.HttpContext.RequestAborted);
            var active = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT EXISTS(
                    SELECT 1 FROM security.user_sessions s
                    JOIN security.user_accounts u ON u.id=s.user_account_id
                    WHERE s.id=@Id AND s.revoked_at IS NULL AND s.expires_at>now() AND u.is_active=true)
                """, new { Id = sessionId }, cancellationToken: context.HttpContext.RequestAborted));
            if (!active) context.RejectPrincipal();
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    if(exception is PostgresException postgres)
    {
        var conflict=postgres.SqlState is PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.UniqueViolation
            or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected;
        var invalid=postgres.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation
            or PostgresErrorCodes.StringDataRightTruncation or PostgresErrorCodes.NumericValueOutOfRange;
        if(conflict||invalid)
        {
            context.Response.StatusCode=conflict?StatusCodes.Status409Conflict:StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new{message=conflict
                ?"La operación entra en conflicto con otro registro o cambio simultáneo. Actualice y vuelva a intentarlo."
                :"Los datos no cumplen las reglas de integridad. Revise los valores y sus relaciones."});
            return;
        }
    }
    if(exception is BadHttpRequestException badRequest)
    {
        context.Response.StatusCode=badRequest.StatusCode;
        await context.Response.WriteAsJsonAsync(new{message="La solicitud no es válida o supera el tamaño permitido."});
        return;
    }
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GlobalException");
    logger.LogError(exception, "Error no controlado. CorrelationId: {CorrelationId}", context.TraceIdentifier);
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new
    {
        message = "Ocurrió un error interno. Consulte los registros técnicos.",
        correlationId = context.TraceIdentifier
    });
}));

if (app.Environment.IsDevelopment()) app.UseCors("development");
app.UseAuthentication();
app.UseMiddleware<CsrfMiddleware>();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<MigrationRunner>().RunAsync();
    await scope.ServiceProvider.GetRequiredService<DbInitializer>().InitializeAsync();
}

app.MapAuthEndpoints();
app.MapPartyEndpoints();
app.MapPropertyEndpoints();
app.MapContractEndpoints();
app.MapInventoryEndpoints();
app.MapDocumentEndpoints();
app.MapFinanceEndpoints();
app.MapMaintenanceEndpoints();
app.MapSystemEndpoints();

app.Run();

public partial class Program;
