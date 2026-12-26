using System.Net;
using Framework.Network;
using InsectSpace.Economy;
using InsectSpace.Cultivation;
using InsectSpace.Server.Cultivation;
using InsectSpace.GuPaths;
using InsectSpace.Server.GuPaths;
using InsectSpace.GuWorkshop;
using InsectSpace.Server.GuWorkshop;
using InsectSpace.Moonlight;

namespace InsectSpace.Server.Economy;

// Dedicated development port. Every loopback connection views ONE fixed local fixture account.
// Production must bind principal through verified authentication and server world routing.
public sealed class LocalEconomyHost : IDisposable
{
    private readonly INetworkServerChannel channel;
    public LocalPlayerServices Player { get; }
    public EconomyService Service => Player.Service;
    public LocalEconomyBattleHost Battle { get; }
    public LocalMoonlightBattleHost Moonlight { get; }
    public CultivationService Cultivation => Player.Cultivation;
    public GuPathService GuPaths => Player.GuPaths;
    public WorkshopService Workshop => Player.Workshop;
    public EconomyPrincipal Principal => Player.Principal;
    public int Port => ((IPEndPoint)channel.LocalEndPoint).Port;
    public LocalEconomyHost(int port, int battlePort = 0, int battleOperationLimit = EconomyService.MaxOperations, bool workshopMode = false,
        int moonlightBattlePort = 0,
        IWorkshopClock workshopClock = null, IWorkshopRandom workshopRandom = null, WorkshopCatalog workshopCatalog = null)
    {
        Player = new LocalPlayerServices(workshopMode, workshopClock, workshopRandom, workshopCatalog);
        Battle = new LocalEconomyBattleHost(Service, Principal, battlePort, battleOperationLimit);
        Moonlight = new LocalMoonlightBattleHost(moonlightBattlePort);
        channel = new TcpServerChannelProvider().CreateChannel("Economy.LocalDevelopment", new LocalPlayerPacketCodec());
        channel.PacketReceived += (peer, packet) =>
        {
            if (packet is WorkshopPacket workshop && workshop.Request != null && Workshop != null)
                peer.Send(WorkshopPacket.FromResponse(Workshop.Handle(Principal, workshop.Request, Cultivation.Snapshot(Principal))));
            else if (packet is GuPacket gu && gu.Request != null && !workshopMode)
                peer.Send(GuPacket.FromResponse(GuPaths.Handle(Principal, gu.Request, Cultivation.Snapshot(Principal), Service.Snapshot(Principal).Phase == ReservePhase.InBattle)));
            else if (packet is EconomyPacket message && message.Request != null)
                peer.Send(EconomyPacket.FromResponse(Service.Handle(Principal, message.Request)));
            else if (packet is BattleResourcePacket battle && battle.Message.Kind == BattleMessageKind.AdmissionRequest)
                peer.Send(BattleResourcePacket.Create(Battle.Admit(peer.Id, battle.Message)));
            else if (packet is MoonlightPacket moonlight && moonlight.Message.Kind == MoonlightMessageKind.AdmissionRequest)
                peer.Send(MoonlightPacket.Create(Moonlight.Admit(peer.Id, moonlight.Message)));
            else if (packet is CultivationPacket growth && growth.Request != null)
                peer.Send(CultivationPacket.FromResponse(Cultivation.Handle(Principal, growth.Request, Service.Snapshot(Principal).Phase == ReservePhase.InBattle)));
            else peer.Close();
        };
        try { channel.Start(IPAddress.Loopback, port); } catch { channel.Dispose(); Battle.Dispose(); Moonlight.Dispose(); throw; }
    }
    public void Tick(float elapsed) { channel.Update(elapsed, elapsed); Battle.Tick(elapsed); Moonlight.Tick(elapsed); }
    public void Dispose() { channel.Dispose(); Battle.Dispose(); Moonlight.Dispose(); } // Pending reserve survives connection loss while this process lives.
}
