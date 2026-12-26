using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;

namespace Emprendemos.Services;

public sealed class ClamAvScanner(IOptions<ClamAvOptions> options, ILogger<ClamAvScanner> logger)
{
    private readonly ClamAvOptions _options = options.Value;

    public async Task<(bool Clean, string Message)> ScanAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled) return (true, "Antivirus opcional desactivado.");

        try
        {
            stream.Position = 0;
            using var client = new TcpClient();
            await client.ConnectAsync(_options.Host, _options.Port, cancellationToken);
            await using var network = client.GetStream();
            var command = Encoding.ASCII.GetBytes("zINSTREAM\0");
            await network.WriteAsync(command, cancellationToken);

            var buffer = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
            {
                var size = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(size, read);
                await network.WriteAsync(size, cancellationToken);
                await network.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            await network.WriteAsync(new byte[4], cancellationToken);
            await network.FlushAsync(cancellationToken);

            var responseBuffer = new byte[2048];
            var responseLength = await network.ReadAsync(responseBuffer.AsMemory(), cancellationToken);
            var response = Encoding.UTF8.GetString(responseBuffer, 0, responseLength).TrimEnd('\0','\r','\n');
            stream.Position = 0;
            return response.EndsWith("OK", StringComparison.OrdinalIgnoreCase)
                ? (true, response)
                : (false, response);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No fue posible completar el análisis ClamAV.");
            stream.Position = 0;
            return (false, "El antivirus no está disponible; el archivo no fue aceptado.");
        }
    }
}
