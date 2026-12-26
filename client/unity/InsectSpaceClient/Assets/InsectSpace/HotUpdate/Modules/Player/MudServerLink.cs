#if !UNITY_5_3_OR_NEWER || (DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN)
using System;
using System.Net;
using Framework.Network;

namespace InsectSpace.Gameplay.Mud
{
    internal sealed class MudServerLink : IDisposable
    {
        private readonly INetworkManager manager;
        private readonly INetworkChannel channel;
        private bool opened;
        private float elapsed;
        private long sequence;
        private string screen;
        public bool Waiting { get; private set; } = true;
        public int Delay { get; private set; }

        public MudServerLink(INetworkManager manager, int port)
        {
            if (port < 1024 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            this.manager = manager;
            channel = manager.CreateNetworkChannel("Mud.Server", "tcp", new MudPacketCodec());
            try
            {
                channel.SetDefaultHandler((_, packet) =>
                {
                    if (!(packet is MudPacket reply) || reply.Kind != MudKind.Screen ||
                        !Waiting || screen != null || reply.Sequence != sequence + 1) return;
                    sequence = reply.Sequence;
                    screen = reply.Text;
                    Delay = reply.Delay;
                });
                channel.Connect(IPAddress.Loopback, port, null);
            }
            catch { Dispose(); throw; }
        }

        public string Poll(float seconds)
        {
            if (Waiting) elapsed += seconds;
            if (elapsed >= 10 || (opened && !channel.Connected))
                throw new InvalidOperationException("LOCAL MUD server unavailable. Reconnect to resume.");
            if (!channel.Connected) return null;
            if (!opened)
            {
                opened = true;
                channel.Send(MudPacket.Create(MudKind.Open));
            }
            if (screen == null) return null;
            Waiting = false;
            string result = screen;
            screen = null;
            return result;
        }

        public void Submit(string command)
        {
            if (Waiting || !channel.Connected) throw new InvalidOperationException("No active MUD prompt.");
            Waiting = true;
            elapsed = 0;
            channel.Send(MudPacket.Create(MudKind.Command, sequence, command));
        }

        public void Dispose() => manager.DestroyNetworkChannel(channel.Name);
    }
}
#endif
