using System.Text;
using System.Text.Json;
using InsectSpace.Server.Economy;

namespace InsectSpace.Server.Gm;

internal static class GmTerminal
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string CommandsPrefix = "--gm-commands=";

    // A misspelled GM option must not fall through to the legacy network host.
    public static bool ValidOptions(string[] args)
    {
        var options = args.Where(a => a.StartsWith("--gm", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (options.Length == 0) return true;
        if (args.Contains("--economy-console") || args.Contains("--validate")) return false;
        if (options.Count(a => a is "--gm" or "--gm-serve" or "--gm-connect" or "--gm-mud") != 1) return false;
        int batches = options.Count(a => a.StartsWith(CommandsPrefix, StringComparison.Ordinal));
        if (batches > 1 || batches == 0 && options.Contains("--gm-stay")) return false;
        return options.All(a => a is "--gm" or "--gm-serve" or "--gm-connect" or "--gm-mud" or "--gm-json" or "--gm-stay" ||
            a.StartsWith(CommandsPrefix, StringComparison.Ordinal));
    }

    public static int Run(LocalPlayerServices player, string[] args, string mode, Action tick = null) =>
        Run(new LocalGmConsole(player).Execute, args, mode, tick);

    public static int Run(Func<string, GmReply> execute, string[] args, string mode, Action tick = null)
    {
        bool persistent = args.Contains("--gm-connect") || args.Contains("--gm-mud");
        bool json = args.Contains("--gm-json");
        bool interactive = !json && !Console.IsInputRedirected && !Console.IsOutputRedirected;
        bool color = interactive && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
        if (Console.IsOutputRedirected) Console.OutputEncoding = new UTF8Encoding(false);
        if (Console.IsInputRedirected) Console.InputEncoding = new UTF8Encoding(false);
        var commands = args.SingleOrDefault(s => s.StartsWith(CommandsPrefix, StringComparison.Ordinal));
        if (!json)
        {
            Write($"InsectSpace  /  LOCAL GM    {mode}", ConsoleColor.Yellow);
            Write(persistent ? "玩家 1  ·  服务端持久存档  ·  林砚" :
                "玩家 1  ·  内存测试服，退出清空  ·  与客户端离线剧情存档独立", ConsoleColor.Cyan);
        }
        if (commands != null)
        {
            string batch = commands[CommandsPrefix.Length..];
            if (string.IsNullOrWhiteSpace(batch) || batch.IndexOfAny(['\r', '\n']) >= 0)
            {
                Print(new(false, "InvalidBatch", "批量命令不能为空，请使用分号分隔。"));
                return 1;
            }
            foreach (string line in batch.Split([';', '；'], StringSplitOptions.TrimEntries))
            {
                tick?.Invoke();
                var reply = execute(line);
                Print(reply);
                if (!reply.Ok) return 1;
                if (reply.Code == "Quit") return 0;
            }
            if (!args.Contains("--gm-stay")) return 0;
        }
        if (!json)
        {
            var status = execute("status");
            Print(status);
            if (!status.Ok) return 1;
            Write("\n[1] 状态 /s    [2] 背包 /b    [3] 目录 /c    蛊虫 /g    元石 /w    帮助 /h    退出 /q", ConsoleColor.Green);
        }

        using var stop = new CancellationTokenSource();
        void Cancel(object sender, ConsoleCancelEventArgs e) { e.Cancel = true; stop.Cancel(); }
        Console.CancelKeyPress += Cancel;
        try
        {
            int exit = 0;
            while (!stop.IsCancellationRequested)
            {
                if (interactive) Console.Write("\nGM[1]> ");
                // Only read on the worker. Network callbacks and GM mutations stay on the host thread.
                var read = Task.Run(Console.ReadLine);
                while (!read.Wait(tick == null ? 100 : 5))
                {
                    if (stop.IsCancellationRequested) return exit;
                    tick?.Invoke();
                }
                if (stop.IsCancellationRequested || read.Result == null) break;
                tick?.Invoke();
                if (interactive && string.IsNullOrWhiteSpace(read.Result)) continue;
                var reply = execute(read.Result);
                Print(reply);
                if (!reply.Ok && !interactive) exit = 1;
                if (reply.Code == "Quit") break;
            }
            return exit;
        }
        finally { Console.CancelKeyPress -= Cancel; }

        void Print(GmReply reply)
        {
            if (json) Console.WriteLine(JsonSerializer.Serialize(new
            {
                mode = persistent ? "local-server" : tick == null ? "local-offline" : "local-loopback",
                reply.Ok, reply.Code, reply.Message, reply.Data, reply.Replayed
            }, Json));
            else Write(reply.Ok ? reply.Message : $"[{reply.Code}] {reply.Message}",
                !reply.Ok ? ConsoleColor.Red : reply.Code == "Granted" ? ConsoleColor.Green : ConsoleColor.Cyan);
        }

        void Write(string text, ConsoleColor tone)
        {
            if (!color) { Console.WriteLine(text); return; }
            var previous = Console.ForegroundColor;
            try { Console.ForegroundColor = tone; Console.WriteLine(text); }
            finally { Console.ForegroundColor = previous; }
        }
    }
}
