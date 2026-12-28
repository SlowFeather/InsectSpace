using System;
using System.Text;
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
using System.Net;
using System.Net.Sockets;
using InsectSpace.Gameplay.Mud;
using UnityEngine;
#endif

namespace InsectSpace.Gameplay.Modules
{
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
    // One UTF-8 command per line; a base64 line keeps multiline replies intact.
    // Only the launcher listens. All game state stays on the module's tick thread.
    internal sealed class MudTerminal : IDisposable
    {
        private readonly MudScreen local;
        private readonly MudServerLink server;
        private readonly string version;
        private readonly bool paced = Array.IndexOf(Environment.GetCommandLineArgs(), "-insectspace-mud-beats") >= 0;
        private readonly TcpClient client = new TcpClient();
        private readonly byte[] input = new byte[512];
        private int used;
        private bool ready;
        private bool closing;

        public MudTerminal(MudPrototypeSession session, string version, int port, MudServerLink server = null)
        {
            this.server = server;
            if (server == null) local = new MudScreen(session);
            this.version = version;
            client.SendTimeout = 3000;
            client.Connect(IPAddress.Loopback, port);
        }

        public void Poll(float seconds)
        {
            if (closing) return;
            string reply = server?.Poll(seconds);
            if (server != null && server.Waiting) return;
            if (!ready)
            {
                ready = true;
                // Older launchers require the original, exact MUD/1 greeting.
                bool capabilities = Array.IndexOf(Environment.GetCommandLineArgs(), "-insectspace-mud-capabilities") >= 0;
                Send("MUD/1 " + version + (capabilities ? " shortcuts" : "") +
                    (server != null ? " authority" : ""));
                Show(reply ?? local.Render(null, paced), server?.Delay ?? local.Delay);
                return;
            }
            if (reply != null)
            {
                Show(reply, server.Delay);
                return;
            }

            var socket = client.Client;
            if (!socket.Poll(0, SelectMode.SelectRead)) return;
            if (socket.Available == 0) { Quit(); return; }
            int count = client.GetStream().Read(input, used, input.Length - used);
            used += count;
            int end = Array.IndexOf(input, (byte)'\n', 0, used);
            if (end < 0)
            {
                if (used == input.Length) Quit();
                return;
            }
            // The launcher waits for a reply before sending another command.
            if (end + 1 != used) { Quit(); return; }
            string command = Encoding.UTF8.GetString(input, 0, end).Trim();
            used = 0;
            if (MudCommands.Resolve(command, false) == "退出")
            {
                Send("BYE");
                Quit();
                return;
            }
            if (server != null) server.Submit(command);
            else Show(local.Render(command, paced), local.Delay);
        }

        private void Show(string text, int delay) => Send((delay == 0 ? "" : "MORE " + delay + " ") +
            Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));

        private void Send(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value + "\n");
            client.GetStream().Write(bytes, 0, bytes.Length);
        }

        private void Quit()
        {
            closing = true;
            Application.Quit(0);
        }

        public void Dispose() => client.Close();
    }
#endif

    internal sealed class MudScreen
    {
        private readonly MudPrototypeSession session;
        private long displayed;
        private string lastStatus;
        private string lastPanel;
        private string lastLocation;

        public MudScreen(MudPrototypeSession session) => this.session = session;
        public int Delay => session.CanSkip ? session.DelayMilliseconds : 0;

        public string Render(string command, bool paced = true, Action afterCommand = null)
        {
            bool refresh = command == null;
            if (command != null)
            {
                string action = MudCommands.Resolve(command, session.SelectingProgress);
                if (session.CanSkip && action == "继续") session.TickNarration(session.DelayMilliseconds / 1000f);
                else session.Submit(command, terminal: true);
                refresh = action == "环顾" || action == "新旅程 确认" || action.StartsWith("跳转", StringComparison.Ordinal);
                afterCommand?.Invoke();
            }
            // Older MUD/1 launchers can only receive one complete response per prompt.
            if (!paced)
                while (session.CanSkip) session.TickNarration(float.MaxValue);
            var text = new StringBuilder();
            var lines = session.Transcript;
            int added = (int)Math.Min(lines.Count, session.LinesWritten - displayed);
            for (int i = lines.Count - added; i < lines.Count; i++)
            {
                if (text.Length > 0 && lines[i].StartsWith("〔", StringComparison.Ordinal)) text.AppendLine();
                text.AppendLine(lines[i]);
            }
            displayed = session.LinesWritten;
            string status = session.SelectingProgress ? null : session.StatusPanel;
            if (session.CanSkip)
            {
                // MORE has no choices. Send the initial status and subsequent changes
                // after settlement, without inserting them into the story transcript.
                if (status != lastStatus)
                {
                    if (text.Length > 0) text.AppendLine();
                    text.Append(status);
                    lastStatus = status;
                }
                lastLocation = null;
                return text.ToString().TrimEnd();
            }
            lastStatus = status;
            bool first = lastPanel == null;
            string panel = ActionPanel(status);
            // Leave the previous choices in scrollback for read-only commands such as stats and help.
            if (refresh || added == 0 || lastLocation != session.Location || lastPanel != panel)
            {
                if (text.Length > 0) text.AppendLine();
                text.AppendLine(panel);
                lastLocation = session.Location;
                lastPanel = panel;
            }
            if (first) text.AppendLine("\n帮助 H    背包 B    属性 S    蛊虫 G    杀招 Z    环顾 L    退出 Q");
            return text.ToString().TrimEnd();
        }

        private string ActionPanel(string status)
        {
            var text = new StringBuilder();
            if (session.SelectingProgress)
            {
                int count = session.CheckpointCount;
                text.Append("预设  ").Append(1 + (session.FirstNumber - 1) / MudPrototypeSession.PageSize)
                    .Append('/').Append((count + MudPrototypeSession.PageSize - 1) / MudPrototypeSession.PageSize).AppendLine();
            }
            else
            {
                text.AppendLine(status);
                if (session.InBattle)
                {
                    var state = session.Battle;
                    text.Append("生命 ").Append(state.PlayerHp).Append('/').Append(state.Rules.PlayerMaxHp)
                        .Append("  真元 ").Append(state.Resource).Append('/').Append(state.Rules.MaxResource)
                        .Append("  草人 ").Append(state.MonsterHp).Append('/').Append(state.Rules.MonsterMaxHp)
                        .Append("  月刃 ").AppendLine(session.BladeStatus);
                }
            }
            text.AppendLine();
            var choices = session.Choices;
            for (int i = 0; i < choices.Count; i++)
            {
                int number = session.FirstNumber + i;
                string alias = session.ChoiceAlias(i);
                text.Append('[').Append(number).Append("] ").Append(choices[i]);
                if (alias != null) text.Append("  /  ").Append(alias);
                text.AppendLine();
            }
            if (session.HasPreviousPage) text.Append("上一页 prev    ");
            if (session.HasNextPage) text.Append("下一页 next    ");
            if (session.SelectingProgress) text.Append("取消 cancel");
            if (session.FreeReply) text.Append("自由回答  /  最多 64 字");
            return text.ToString().TrimEnd();
        }

    }
}
