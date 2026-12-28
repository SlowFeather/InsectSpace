using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace InsectSpace.Terminal
{
    // Only MORE may carry a status-only footer. A regular /s or /b reply can
    // contain the same rows but must stay in the log.
    public sealed class MudReply
    {
        private const string PlayerStatus = @"[^\n]+ · [^\n]+\n背包  [^\n]+(?:\n蛊虫  [^\n]+)?";
        private static readonly Regex Nameplate = new Regex(@"\A〔(?<name>[\u4e00-\u9fff]{2}) · UID：(?<uid>[1-9][0-9]{7})〕\n");
        private static readonly Regex BeatFooter = new Regex(@"(?:\A|\n\n)(?<status>" + PlayerStatus + @")\z");
        private static readonly Regex Footer = new Regex(
            @"(?:\A|\n\n)(?<status>(?:" + PlayerStatus + @"(?:\n生命 [^\n]+)?|预设  \d+/\d+))" +
            @"\n\n(?<actions>\[\d+\] [^\n]+(?:\n[^\n]+)*)(?:\n\n帮助 (?:/h|H)[^\n]*)?\z");
        private static readonly Regex Choice = new Regex(@"^\[(\d+)\] (.+?)(?:  /  (.+))?$");

        public readonly string[] Lines;
        public readonly string[] Status;
        public readonly string[] Actions;
        public readonly string PlayerName, Uid;
        public readonly bool Narration;
        public bool Battle { get { return Status != null && Status[Status.Length - 1].StartsWith("生命 "); } }

        public MudReply(string message, int delay, string command, MudReply previous)
        {
            var text = Regex.Replace(message.Replace("\r\n", "\n").Replace('\r', '\n'), @"[\x00-\x09\x0b-\x1f\x7f-\x9f]", "");
            if (previous == null && string.IsNullOrEmpty(command))
            {
                var identity = Nameplate.Match(text);
                if (identity.Success)
                {
                    PlayerName = identity.Groups["name"].Value;
                    Uid = identity.Groups["uid"].Value;
                    text = text.Substring(identity.Length);
                }
            }
            var panel = (delay > 0 ? BeatFooter : Footer).Match(text);
            if (panel.Success)
            {
                Status = panel.Groups["status"].Value.Split('\n');
                if (delay == 0) Actions = panel.Groups["actions"].Value.Split('\n');
                text = text.Substring(0, panel.Index);
            }
            Lines = text.Length == 0 ? new string[0] : text.Split('\n');
            // The last line of a beat has no MORE prefix. Fast-forward already
            // returns all remaining lines together, including item receipts.
            if (command == "skip" || Battle) return;
            if (delay > 0 || command == "continue" || previous == null) Narration = true;
            else if (!previous.Battle)
                Narration = text.StartsWith("我：") || (!text.StartsWith("〔") && previous.Selected(command));
        }

        // Consecutive steps can produce story text with neither a heading nor a new footer.
        private bool Selected(string command)
        {
            if (string.IsNullOrWhiteSpace(command) || Status == null || Status[0].StartsWith("预设  ")) return false;
            string input = command.Trim();
            foreach (string action in Actions)
            {
                var option = Choice.Match(action);
                if (option.Success && (option.Groups[1].Value == input || option.Groups[2].Value == input ||
                    option.Groups[3].Value.Equals(input, StringComparison.OrdinalIgnoreCase))) return true;
            }
            return false;
        }

        public bool Types(string line)
        {
            return Narration && line.Length > 0 && !line.StartsWith("〔") && !line.StartsWith("【") &&
                !line.StartsWith("我：") && !line.StartsWith("服务端进度") &&
                !line.StartsWith("已载入本机进度") && !line.StartsWith("新旅程");
        }
    }

    // Windows console only. Rendering and its clock never drive the battle simulation.
    public sealed class MudConsole : IDisposable
    {
        private const int GlyphMilliseconds = 30;
        private static readonly string[] Commands = { "帮助 H", "背包 B", "属性 S", "蛊虫 G", "杀招 Z", "环顾 L", "退出 Q" };
        private readonly string chapter, chapterName;
        private readonly bool color, online;
        private string playerName, uid;
        private readonly IntPtr output;
        private readonly int originalMode;
        private readonly bool originalCursor = Console.CursorVisible;
        private readonly List<string> history = new List<string>();
        private MudReply panel;
        private string[] status = new string[0];
        private string menuBar;
        private string[] previous;
        private int columns, width, height, top, scroll, pageSize;
        private bool playing;
        private string draft = "";
        private int caret;

        [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int handle);
        [DllImport("kernel32.dll")] private static extern bool GetConsoleMode(IntPtr handle, out int mode);
        [DllImport("kernel32.dll")] private static extern bool SetConsoleMode(IntPtr handle, int mode);

        public MudConsole(string chapter, string chapterName, bool online, bool color)
        {
            this.chapter = chapter;
            this.chapterName = chapterName;
            this.online = online;
            if (!color || Console.IsOutputRedirected) return;
            const int stdout = -11, virtualTerminalProcessing = 4;
            output = GetStdHandle(stdout);
            this.color = GetConsoleMode(output, out originalMode) &&
                SetConsoleMode(output, originalMode | virtualTerminalProcessing);
        }

        // Preserve text elements (surrogate pairs and combining marks) across wraps.
        private static int Cells(string text, int i)
        {
            int c = char.IsSurrogatePair(text, i) ? char.ConvertToUtf32(text, i) : text[i];
            return (c >= 0x1100 && c <= 0x115f) || (c >= 0x2e80 && c <= 0xa4cf) ||
                (c >= 0xac00 && c <= 0xd7a3) || (c >= 0xf900 && c <= 0xfaff) ||
                (c >= 0xfe10 && c <= 0xfe6f) || (c >= 0xff01 && c <= 0xff60) ||
                (c >= 0xffe0 && c <= 0xffe6) || c >= 0x1f300 ? 2 : 1;
        }

        private static int Size(string text)
        {
            int n = 0;
            for (int i = 0; i < text.Length; i += StringInfo.GetNextTextElement(text, i).Length)
                n += Cells(text, i);
            return n;
        }

        public static IEnumerable<string> Wrap(string text, int columns)
        {
            int start = 0, last = 0, used = 0;
            for (int i = 0; i < text.Length; i += StringInfo.GetNextTextElement(text, i).Length)
            {
                int cells = Cells(text, i);
                if (used + cells > columns && i > start)
                {
                    bool hanging = "，。！？、；：”」）".IndexOf(text[i]) >= 0 && last > start &&
                        Cells(text, last) + cells <= columns;
                    int next = hanging ? last : i;
                    yield return text.Substring(start, next - start);
                    start = next;
                    used = hanging ? Cells(text, last) : 0;
                }
                last = i;
                used += cells;
            }
            yield return text.Substring(start);
        }

        private static string Clip(string line, int columns)
        {
            foreach (string row in Wrap(line, columns)) return row;
            return "";
        }

        private static string Align(string left, string right, int cells)
        {
            return left + new string(' ', Math.Max(0, cells - Size(left) - Size(right))) + right;
        }

        public static string Heading(string chapter, string name, bool online, string player, string uid, int cells)
        {
            string heading = " " + chapter + "   " + name;
            string mode = online ? "在线" : "离线预览";
            string account = player ?? "";
            if (online && !string.IsNullOrEmpty(uid)) account += "  UID：" + uid;
            string info = string.IsNullOrEmpty(account) ? mode : mode + "  ·  " + account;
            if (Size(heading) + Size(info) + 3 <= cells) return Align(heading, info, cells);
            info = mode + "  " + account;
            if (Size(name) + Size(info) + 2 <= cells) return Align(name, info, cells);
            if (Size(mode) + Size(account) + 1 <= cells) return Align(mode, account, cells);
            return Align(mode, "UID：" + uid, cells);
        }

        private string Rule(string label, string hint)
        {
            string left = "── " + label + " ";
            if (Size(left) + Size(hint) + 4 > width) hint = "";
            string end = hint == "" ? "" : " " + hint;
            return left + new string('─', width - Size(left) - Size(end)) + end;
        }

        public static string MenuBar(int columns)
        {
            foreach (string separator in new[] { "    │    ", "   │   ", "  │  ", " │ ", "  ", " " })
            {
                string menu = string.Join(separator, Commands);
                if (Size(menu) <= columns) return menu;
            }
            const string compact = "帮助 H │ 背包 B │ 属性 S │ 退出 Q";
            return Size(compact) <= columns ? compact : "帮助 H │ 退出 Q";
        }

        public static string StatusLine(string line, int cells)
        {
            int split = line.IndexOf("    元石 ", StringComparison.Ordinal);
            if (split < 0 || Size(line) > cells) return line;
            return Align(line.Substring(0, split), line.Substring(split + 4), cells);
        }

        public static IEnumerable<string> ActionLines(string[] actions, int cells)
        {
            const string separator = "  /  ";
            int widest = 0;
            foreach (string action in actions)
            {
                int split = action.IndexOf(separator, StringComparison.Ordinal);
                if (split > 0 && action.StartsWith("[")) widest = Math.Max(widest, Size(action.Substring(0, split)));
            }
            foreach (string action in actions)
            {
                string line = action;
                int split = action.IndexOf(separator, StringComparison.Ordinal);
                if (split > 0 && action.StartsWith("[") && widest + Size(action.Substring(split)) <= cells)
                    line = Align(action.Substring(0, split), "", widest) + action.Substring(split);
                foreach (string row in Wrap(line, cells)) yield return row;
            }
        }

        // Colour only after wrapping. Escape sequences never take up cells in the layout.
        private const string Reset = "\x1b[0m", Pearl = "\x1b[38;2;222;232;235m",
            Moonlight = "\x1b[38;2;153;204;241m", Jade = "\x1b[38;2;141;213;191m",
            Orchid = "\x1b[38;2;231;173;202m", Muted = "\x1b[38;2;148;167;180m",
            Hairline = "\x1b[38;2;63;93;108m", Wash = "\x1b[48;2;19;36;45m",
            Seal = "\x1b[48;2;37;81;96;38;2;229;251;246m", Bronze = "\x1b[38;2;221;193;135m";

        public static string PaintMenu(string menu)
        {
            return Wash + Pearl + Regex.Replace(menu, @"[A-Z]|│", m => m.Value == "│"
                ? Hairline + m.Value + Pearl : Moonlight + "\x1b[4m" + m.Value + "\x1b[24m" + Pearl);
        }

        private static string StoryInk(string line)
        {
            if (line.StartsWith("〔") || line.StartsWith("生命 ")) return Moonlight;
            if (line.StartsWith("我：")) return Jade;
            if (line.StartsWith("服务端进度") || line.StartsWith("已载入本机进度")) return Muted;
            return Pearl;
        }

        private string Paint(string row, int index, int divider)
        {
            if (!color || row.Length == 0) return row;
            if (index == 0)
            {
                string mark = " " + chapter + " ";
                return Moonlight + row.Replace(mark, Seal + mark + Reset + Moonlight)
                    .Replace("在线", Jade + "在线" + Pearl).Replace("离线预览", Muted + "离线预览" + Pearl)
                    .Replace("UID：", Muted + "UID：");
            }
            if (index == 1)
                return PaintMenu(row);
            if (index == 2 || index == divider)
            {
                int start = row.IndexOf('─', 2);
                int end = row.LastIndexOf('─') + 1;
                return (index == 2 ? Moonlight : Jade) + row.Insert(end, Muted).Insert(start, Hairline).Insert(2, Pearl);
            }
            if (index == height - 1)
                return Wash + (playing ? Muted + row.Replace("回车", Jade + "回车" + Muted).Replace("空格", Jade + "空格" + Muted)
                    : Jade + row.Insert(row.IndexOf('>') + 1, Pearl));
            if (row.StartsWith("【系统提示】")) return Orchid + "【系统提示】" + Bronze + row.Substring("【系统提示】".Length);
            if (index > divider)
            {
                if (row.StartsWith("[") && row.Contains("] "))
                {
                    int n = row.IndexOf(']') + 1;
                    return Jade + row.Substring(0, n) + Pearl + row.Substring(n).Replace("  /  ", Muted + "  /  ");
                }
                if (row.StartsWith("背包  ") || row.StartsWith("蛊虫  ")) return Jade + row.Substring(0, 2) + Pearl + row.Substring(2);
                if (row.StartsWith("自由回答 ") || row.StartsWith("上一页 ") || row.StartsWith("下一页 ")) return Muted + row;
                int dot = row.IndexOf(" · ", StringComparison.Ordinal);
                if (dot > 0) return Moonlight + row.Substring(0, dot) + Pearl + row.Substring(dot).Replace(" 元石 ", Bronze + " 元石 ");
            }
            return StoryInk(row) + row;
        }

        private void Draw()
        {
            try
            {
                int w = Console.WindowWidth, h = Console.WindowHeight, y = Console.WindowTop;
                if (w < 22 || h < 8)
                {
                    if (previous != null || columns != w || height != h)
                    {
                        Console.SetCursorPosition(0, y);
                        Console.Write(Clip("请拉大窗口", w - 1));
                    }
                    previous = null;
                    columns = w;
                    height = h;
                    return;
                }
                if (previous == null || columns != w || height != h || top != y)
                {
                    columns = w;
                    width = Math.Min(112, w - (w >= 64 ? 4 : 2));
                    height = h;
                    top = y;
                    string menu = MenuBar(width);
                    menuBar = Align(new string(' ', (width - Size(menu)) / 2) + menu, "", width);
                    previous = null;
                }

                int margin = (w - width) / 2;
                int inset = width >= 60 ? 2 : 0;
                int body = width - 2 * inset;
                int gap = h >= 28 ? 1 : 0;
                int headerRows = 3 + gap;
                // Reserve two log lines, the player divider and the input row below the header.
                int available = h - headerRows - 4;
                var controls = new List<string>();
                foreach (string line in status) controls.AddRange(Wrap(StatusLine(line, body), body));
                if (panel != null && !playing)
                {
                    int statusRows = controls.Count;
                    controls.AddRange(ActionLines(panel.Actions, body));
                    if (controls.Count < Math.Min(8, available)) controls.Insert(statusRows, "");
                }
                if (gap > 0 && controls.Count < 8) controls.Insert(0, "");
                int room = Math.Min(available, Math.Max(8, controls.Count));
                // On small windows keep the actions visible. Overflow remains accessible in scrollback.
                int overflow = Math.Max(0, controls.Count - room);
                int divider = h - room - 2;
                pageSize = divider - headerRows;
                var log = new List<string>();
                foreach (string line in history) log.AddRange(Wrap(line, body));
                for (int i = 0; i < overflow; i++) log.Add(controls[i]);
                scroll = Math.Min(scroll, Math.Max(0, log.Count - pageSize));
                var rows = new string[h];
                rows[0] = Heading(chapter, chapterName, online, playerName, uid, width);
                rows[1] = menuBar;
                rows[2] = Rule("系统提示区", log.Count > pageSize ? (scroll > 0 ? "回看  " : "") + "PgUp / PgDn" : "");
                int first = Math.Max(0, log.Count - pageSize - scroll);
                for (int i = 0; i < pageSize && first + i < log.Count; i++) rows[headerRows + i] = log[first + i];
                rows[divider] = Rule("玩家操作区", playing ? "旁白" : "");
                for (int i = overflow; i < controls.Count; i++) rows[divider + 1 + i - overflow] = controls[i];

                int start = 0, cursor = Size(draft.Substring(0, caret));
                while (cursor > body - 3)
                {
                    cursor -= Cells(draft, start);
                    start += StringInfo.GetNextTextElement(draft, start).Length;
                }
                string input = playing ? Clip("回车 读完本段    空格 快进至抉择", body) :
                    "> " + Clip(draft.Substring(start), body - 2);
                rows[h - 1] = Align(new string(' ', inset) + input, "", width);
                Console.CursorVisible = false;
                for (int i = 0; i < h; i++)
                {
                    string row = rows[i] ?? "";
                    if (previous != null && previous[i] == rows[i]) continue;
                    bool indented = i >= headerRows && i != divider && i < h - 1;
                    int left = margin + (indented ? inset : 0);
                    // During typing only append the new glyph. Clear the tail on shorter replacements.
                    string old = previous == null ? null : previous[i];
                    if (i >= headerRows && i < divider && !string.IsNullOrEmpty(old) && row.StartsWith(old, StringComparison.Ordinal))
                    {
                        Console.SetCursorPosition(left + Size(old), top + i);
                        Console.Write((color ? StoryInk(row) : "") + row.Substring(old.Length) + (color ? Reset : ""));
                    }
                    else
                    {
                        Console.SetCursorPosition(previous == null ? 0 : margin, top + i);
                        int clear = previous == null ? w - 1 : margin + width;
                        Console.Write(new string(' ', previous == null ? left : left - margin) + Paint(row, i, divider) +
                            (color ? Reset : "") + new string(' ', Math.Max(0, clear - left - Size(row))));
                    }
                }
                previous = rows;
                if (!playing)
                {
                    Console.SetCursorPosition(margin + inset + 2 + cursor, top + h - 1);
                    Console.CursorVisible = true;
                }
            }
            catch (ArgumentOutOfRangeException) { previous = null; } // resized between measuring and painting
        }

        private void Append(string line)
        {
            if (history.Count >= 180) history.RemoveAt(0);
            history.Add(line);
        }

        public string Show(string message, int delay, string command)
        {
            var reply = new MudReply(message, delay, command, panel);
            // Paint the new status before the first glyph, but leave choices locked until the last.
            if (reply.Status != null) status = reply.Status;
            if (online && reply.PlayerName != null)
            {
                playerName = reply.PlayerName;
                uid = reply.Uid;
            }
            else if (playerName == null && status.Length > 0)
            {
                int dot = status[0].IndexOf(" · ", StringComparison.Ordinal);
                if (dot > 0) playerName = status[0].Substring(0, dot);
            }
            playing = delay > 0 || Array.Exists(reply.Lines, reply.Types);
            scroll = 0;
            var timer = Stopwatch.StartNew();
            // MORE means there is another beat. Pace glyphs, not the pause after a beat.
            int nextGlyph = 0;
            string next = null;
            foreach (string line in reply.Lines)
            {
                if (history.Count > 0 && line.StartsWith("〔") && history[history.Count - 1] != "") Append("");
                if (!reply.Types(line) || next != null) { Append(line); continue; }
                Append("");
                foreach (int i in StringInfo.ParseCombiningCharacters(line))
                {
                    next = Wait(timer, nextGlyph, delay == 0);
                    if (next != null) { history[history.Count - 1] = line; break; }
                    int end = i + StringInfo.GetNextTextElement(line, i).Length;
                    history[history.Count - 1] = line.Substring(0, end);
                    Draw();
                    nextGlyph += GlyphMilliseconds;
                }
            }
            if (reply.Actions != null) panel = reply;
            playing = delay > 0;
            Draw();
            if (!playing) return null;
            return next ?? "continue";
        }

        private string Wait(Stopwatch timer, int until, bool last)
        {
            while (timer.ElapsedMilliseconds < until)
            {
                if (Console.KeyAvailable)
                {
                    var key = Console.ReadKey(true);
                    if (key.Key == ConsoleKey.Spacebar) return "skip";
                    if (key.Key == ConsoleKey.Enter) return "continue";
                    if (last && !char.IsControl(key.KeyChar))
                    {
                        draft += key.KeyChar;
                        caret = draft.Length;
                        return "continue";
                    }
                }
                Thread.Sleep(10);
            }
            return null;
        }

        public string ReadCommand()
        {
            while (true)
            {
                if (!Console.KeyAvailable)
                {
                    if (columns != Console.WindowWidth || height != Console.WindowHeight) Draw();
                    Thread.Sleep(25);
                    continue;
                }
                var key = Console.ReadKey(true);
                int before = caret;
                if (before > 0) before = Array.FindLast(StringInfo.ParseCombiningCharacters(draft), i => i < caret);
                int after = caret < draft.Length ? caret + StringInfo.GetNextTextElement(draft, caret).Length : caret;
                switch (key.Key)
                {
                    case ConsoleKey.Enter:
                        string command = draft;
                        draft = "";
                        caret = 0;
                        return command;
                    case ConsoleKey.PageUp: scroll += pageSize; break;
                    case ConsoleKey.PageDown: scroll = Math.Max(0, scroll - pageSize); break;
                    case ConsoleKey.Backspace: draft = draft.Remove(before, caret - before); caret = before; break;
                    case ConsoleKey.Delete: draft = draft.Remove(caret, after - caret); break;
                    case ConsoleKey.LeftArrow: caret = before; break;
                    case ConsoleKey.RightArrow: caret = after; break;
                    case ConsoleKey.Home: caret = 0; break;
                    case ConsoleKey.End: caret = draft.Length; break;
                    case ConsoleKey.Escape: draft = ""; caret = 0; scroll = 0; break;
                    default:
                        if (!char.IsControl(key.KeyChar) && draft.Length < 1024)
                            draft = draft.Insert(caret++, key.KeyChar.ToString());
                        break;
                }
                Draw();
            }
        }

        public void Suspend()
        {
            previous = null;
            if (color) Console.Write(Reset);
            Console.CursorVisible = originalCursor;
            Console.SetCursorPosition(0, Console.WindowTop + Console.WindowHeight - 1);
            Console.WriteLine();
        }

        public void Dispose()
        {
            if (previous != null) Suspend();
            if (color) SetConsoleMode(output, originalMode);
        }
    }
}
