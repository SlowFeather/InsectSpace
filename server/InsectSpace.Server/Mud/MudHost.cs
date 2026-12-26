using System.Net;
using Framework.Network;
using InsectSpace.Gameplay.Mud;
using InsectSpace.Server.Gm;

namespace InsectSpace.Server.Mud;

internal sealed class MudHost : IDisposable
{
    private readonly MudStore store;
    private readonly MudPlayer player;
    private readonly INetworkServerChannel channel;
    private readonly GmPipe gm;
    private INetworkServerSession active;
    private long sequence;
    private Exception fault;
    public int Port => ((IPEndPoint)channel.LocalEndPoint).Port;

    public MudHost(int port, string path, string scriptPath = null)
    {
        store = new MudStore(path);
        try
        {
            player = new MudPlayer(store, scriptPath);
            channel = new TcpServerChannelProvider().CreateChannel("Mud.Local", new MudPacketCodec());
            channel.PacketReceived += Receive;
            channel.SessionClosed += peer =>
            {
                if (active?.Id != peer.Id) return;
                active = null;
                player.Close();
            };
            channel.Start(IPAddress.Loopback, port);
            gm = new GmPipe(Port);
        }
        catch { Dispose(); throw; }
    }

    private void Receive(INetworkServerSession peer, Packet packet)
    {
        if (fault != null || packet is not MudPacket request || request.Kind == MudKind.Screen)
        { peer.Close(); return; }
        bool open = request.Kind == MudKind.Open;
        if (open)
        {
            if (active?.Id == peer.Id) { peer.Close(); return; }
            active?.Close();
            active = peer;
            sequence = 0;
        }
        else if (active?.Id != peer.Id || request.Sequence != sequence)
        { peer.Close(); return; }

        (string Text, int Delay) result;
        try { result = open ? player.Open() : player.Submit(request.Text); }
        catch (Exception ex)
        {
            // Never acknowledge an uncommitted change or continue from dirty memory.
            fault = ex;
            peer.Close();
            return;
        }
        peer.Send(MudPacket.Create(MudKind.Screen, ++sequence, result.Text, result.Delay));
    }

    public void Tick(float elapsed)
    {
        channel.Update(elapsed, elapsed);
        if (fault != null) throw new InvalidOperationException("MUD transaction failed.", fault);
        gm.Tick(player.ExecuteGm);
    }

    public GmReply ExecuteGm(string command) => player.ExecuteGm(command);

    public void Dispose()
    {
        gm?.Dispose();
        channel?.Dispose();
        player?.Dispose();
        store.Dispose();
    }
}
