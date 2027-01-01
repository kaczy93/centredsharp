using System.Net;
using System.Net.Sockets;
using System.Reflection;
using CentrED.Client;
using CentrED.Network;

namespace CentrED.Tests;

public class ClientConnectionTests
{
    private const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    // A client past the login, without a real server
    private static (CentrEDClient Client, Socket Server) Connected()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Connect(listener.LocalEndpoint);
        var client = new CentrEDClient();
        typeof(CentrEDClient).GetProperty("NetState", ANY)!.SetValue(client, new NetState<CentrEDClient>(client, socket));
        typeof(CentrEDClient).GetProperty(nameof(client.State))!.SetValue(client, ClientState.Running);
        return (client, listener.AcceptSocket());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ServerGone_TellsEverybodyOnce(bool pendingData, bool disconnect)
    {
        var (client, server) = Connected();
        var raised = 0;
        client.Disconnected += () => raised++;
        // closed at once, as when the server is stopped
        server.LingerState = new LingerOption(true, 0);
        server.Close();
        await Task.Delay(100);
        if (pendingData)
            client.Send(new NoOpPacket());

        // must not wait forever for a socket that is gone
        var work = Task.Run(disconnect ? client.Disconnect : client.Update);
        Assert.Same(work, await Task.WhenAny(work, Task.Delay(10000)));
        await work;

        Assert.False(client.Running);
        Assert.Equal(1, raised);
    }
}
