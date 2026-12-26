using System;
using System.IO;
using System.Text;
using Framework;
using Framework.Network;

namespace InsectSpace.Gameplay.Mud
{
    // Dedicated loopback protocol. A command can only act on the prompt the server just sent.
    internal enum MudKind : byte { Open = 1, Command, Screen }

    internal sealed class MudPacket : Packet
    {
        public override int Id => 2007;
        public MudKind Kind { get; private set; }
        public long Sequence { get; private set; }
        public int Delay { get; private set; }
        public string Text { get; private set; }

        public static MudPacket Create(MudKind kind, long sequence = 0, string text = "", int delay = 0)
        {
            var packet = ReferencePool.Acquire<MudPacket>();
            packet.Kind = kind;
            packet.Sequence = sequence;
            packet.Text = text;
            packet.Delay = delay;
            return packet;
        }

        public override void Clear() { Kind = 0; Sequence = 0; Text = null; Delay = 0; }
    }

    internal sealed class MudPacketCodec : INetworkPacketCodec
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        public int MaxPacketSize => 32768;
        private const int Header = 21;

        private static bool Valid(MudKind kind, long sequence, int delay, string text)
        {
            if (text == null) return false;
            if (kind == MudKind.Screen) return sequence > 0 && delay >= 0 && delay <= 9000 && text.Length > 0;
            if (delay != 0) return false;
            if (kind == MudKind.Open) return sequence == 0 && text.Length == 0;
            if (kind != MudKind.Command || sequence <= 0 || text.Length > 65) return false;
            foreach (char c in text) if (char.IsControl(c)) return false;
            return true;
        }

        public bool Encode<T>(T packet, out byte[] payload) where T : Packet
        {
            payload = null;
            if (!(packet is MudPacket p) || !Valid(p.Kind, p.Sequence, p.Delay, p.Text)) return false;
            try
            {
                if (Utf8.GetByteCount(p.Text) > MaxPacketSize - Header) return false;
                using (var buffer = new MemoryStream())
                using (var writer = new BinaryWriter(buffer, Utf8))
                {
                    writer.Write(1);
                    writer.Write(p.Id);
                    writer.Write((byte)p.Kind);
                    writer.Write(p.Sequence);
                    writer.Write(p.Delay);
                    writer.Write(Utf8.GetBytes(p.Text));
                    payload = buffer.ToArray();
                    return true;
                }
            }
            catch (EncoderFallbackException) { return false; }
        }

        public Packet Decode(byte[] payload, int offset, int count, out object customErrorData)
        {
            customErrorData = "Invalid MUD/1 packet.";
            if (payload == null || offset < 0 || count < Header || count > MaxPacketSize ||
                offset > payload.Length - count) return null;
            using (var reader = new BinaryReader(new MemoryStream(payload, offset, count, false), Utf8))
            {
                if (reader.ReadInt32() != 1 || reader.ReadInt32() != 2007) return null;
                var kind = (MudKind)reader.ReadByte();
                long sequence = reader.ReadInt64();
                int delay = reader.ReadInt32();
                string text;
                try { text = Utf8.GetString(payload, offset + Header, count - Header); }
                catch (DecoderFallbackException) { return null; }
                if (!Valid(kind, sequence, delay, text)) return null;
                customErrorData = null;
                return MudPacket.Create(kind, sequence, text, delay);
            }
        }
    }
}
