using System.Net;
using System.Net.Sockets;

static class BosKapi
{
    /// <summary>Sistemin o an boş dediği bir kapı.</summary>
    public static int Al()
    {
        using var d = new TcpListener(IPAddress.Loopback, 0);
        d.Start();
        return ((IPEndPoint)d.LocalEndpoint).Port;
    }
}
