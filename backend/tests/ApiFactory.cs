using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Emprendemos.Services;

namespace Emprendemos.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string Username { get; } = "test_" + Guid.NewGuid().ToString("N");
    public string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    public string SupportUsername { get; } = "support_" + Guid.NewGuid().ToString("N");
    public string SupportPassword { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    public string FilesRoot { get; } = Path.Combine(Path.GetTempPath(), "emprendemos-tests-" + Guid.NewGuid());
    public bool EnableRecoveryEmail { get; set; }
    public FakeRecoveryEmailSender Mail { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connection = Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Ejecute las pruebas con PRUEBAS.ps1: necesitan PostgreSQL de prueba aislado.");
        if (!new Npgsql.NpgsqlConnectionStringBuilder(connection).Database!.EndsWith("_tests", StringComparison.Ordinal))
            throw new InvalidOperationException("Las pruebas funcionales requieren una base cuyo nombre termine en _tests.");
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connection);
        builder.UseSetting("Migrations:Path", Environment.GetEnvironmentVariable("TEST_MIGRATIONS_PATH") ?? "/migrations");
        builder.UseSetting("Files:RootPath", FilesRoot);
        builder.UseSetting("ClamAv:Enabled", "false");
        builder.UseSetting("Bootstrap:SystemUsername", Username);
        builder.UseSetting("Bootstrap:SystemPasswordBase64", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Password)));
        builder.UseSetting("Bootstrap:DeveloperUsername", SupportUsername);
        builder.UseSetting("Bootstrap:DeveloperPasswordBase64", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(SupportPassword)));
        builder.ConfigureTestServices(services=>
        {
            Mail.IsAvailable=EnableRecoveryEmail;
            services.RemoveAll<IRecoveryEmailSender>();
            services.AddSingleton<IRecoveryEmailSender>(Mail);
        });
    }

    public async Task<HttpClient> LoginAsync(bool support = false)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = support ? SupportUsername : Username,
            password = support ? SupportPassword : Password
        });
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", json.GetProperty("csrfToken").GetString());
        return client;
    }
}
