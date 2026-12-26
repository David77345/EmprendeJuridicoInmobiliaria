using System.Text.Json;
using Dapper;
using Emprendemos.Services;

namespace Emprendemos.Infrastructure;

// Invoked only as a local process with the installation's database access.
// It is deliberately not exposed through an HTTP endpoint.
public static class LocalRecoveryCommand
{
    public static async Task<int> RunAsync(string[] args,IServiceProvider services)
    {
        try
        {
            using var scope=services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<MigrationRunner>().RunAsync();
            if(args.Length==2&&args[1]=="list")
            {
                await using var connection=await scope.ServiceProvider.GetRequiredService<Database>().OpenConnectionAsync();
                var accounts=await connection.QueryAsync("SELECT username,account_type,is_active FROM security.user_accounts ORDER BY account_type,username");
                Console.WriteLine(JsonSerializer.Serialize(accounts));
                return 0;
            }
            if(args.Length==4&&args[1]=="issue"&&!string.IsNullOrWhiteSpace(args[2]))
            {
                var ticket=await scope.ServiceProvider.GetRequiredService<RecoveryService>().IssueLocalResetAsync(args[2],args[3],CancellationToken.None);
                if(ticket is null){Console.Error.WriteLine("No existe una cuenta activa con ese usuario. Las cuentas deshabilitadas no se reactivan mediante recuperación.");return 2;}
                Console.WriteLine(JsonSerializer.Serialize(ticket,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase}));
                return 0;
            }
            Console.Error.WriteLine("Use RECUPERAR_ACCESO.ps1 desde la carpeta de la instalación.");
            return 2;
        }
        catch(Exception)
        {
            Console.Error.WriteLine("No se pudo preparar la recuperación local. Compruebe el estado de la instalación y la conexión a su base de datos.");
            return 1;
        }
    }
}
