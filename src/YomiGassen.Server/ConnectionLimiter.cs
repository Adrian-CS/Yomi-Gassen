using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace YomiGassen.Server;

/// <summary>Cuenta las conexiones abiertas por dirección IP. Solo en memoria: ninguna IP se guarda.</summary>
public sealed class ConnectionLimiter(IOptions<GameOptions> options)
{
    private readonly ConcurrentDictionary<string, int> _open = new();

    public bool TryAcquire(string ip)
    {
        if (_open.AddOrUpdate(ip, 1, (_, count) => count + 1) <= options.Value.MaxConnectionsPerIp)
        {
            return true;
        }

        Release(ip);
        return false;
    }

    public void Release(string ip)
    {
        if (_open.AddOrUpdate(ip, 0, (_, count) => count - 1) <= 0)
        {
            _open.TryRemove(new KeyValuePair<string, int>(ip, 0));
        }
    }
}
