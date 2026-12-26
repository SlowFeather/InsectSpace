using System.Diagnostics;
using System.Net;
using Framework;
using Framework.Network;
using Framework.Network.Kcp;
using InsectSpace.Config;
using InsectSpace.Network;
using InsectSpace.Simulation;
using Luban;
using InsectSpace.Server.Economy;
using InsectSpace.Server.Gm;
using InsectSpace.Server.Mud;

#if SERVER_BACKGROUND
Environment.ExitCode = RunBackground(args);

static int RunBackground(string[] args)
{
    try
    {
        // Only one instance can write this build's log. Windows releases the handle on End task.
        string logName = args.Contains("--validate") ? "validation.log" : "server.log";
        using var file = new FileStream(Path.Combine(AppContext.BaseDirectory, logName),
            FileMode.Create, FileAccess.Write, FileShare.Read);
        using var log = new StreamWriter(file) { AutoFlush = true };
        Console.SetOut(log);
        Console.SetError(log);
        log.WriteLine($"{DateTimeOffset.Now:O} LOCAL BACKGROUND pid={Environment.ProcessId}");
        try
        {
            if (args.Any(a => a.StartsWith("--gm", StringComparison.OrdinalIgnoreCase) || a == "--economy-console"))
                throw new ArgumentException("Use the console build for GM or interactive commands.");
            Run(args, background: true);
            return Environment.ExitCode;
        }
        catch (Exception ex)
        {
            log.WriteLine($"SERVER_FAILED {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        return 2;
    }
}
#else
Run(args, background: false);
#endif

static void Run(string[] args, bool background)
{
    bool gm = args.Contains("--gm");
    bool serve = args.Contains("--gm-serve");
    if (!GmTerminal.ValidOptions(args))
    {
        Console.Error.WriteLine("Invalid GM options. Choose --gm-connect, --gm-mud, --gm (offline) or --gm-serve (workshop).");
        Environment.ExitCode = 2;
        return;
    }
    if (gm)
    {
        Environment.ExitCode = GmTerminal.Run(new LocalPlayerServices(workshopMode: true), args, "离线 · 无网络监听");
        return;
    }
    if (args.Contains("--gm-connect"))
    {
        int port = ReadPort("--mud-port", 17779);
        GmReply Execute(string command)
        {
            try { return GmPipe.Send(port, command).GetAwaiter().GetResult(); }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
            {
                return new(false, "ServerUnavailable",
                    $"角色服 {port} 未响应。请检查 tools\\Start-InsectSpaceServer.cmd Background -ServerPort {port}。未启用离线 GM，未自动重试。");
            }
        }
        Environment.ExitCode = GmTerminal.Run(Execute, args, $"已选择本机角色服 · 127.0.0.1:{port}");
        return;
    }
    if ((background || args.Contains("--gm-mud")) && !args.Contains("--validate"))
    {
        int port = ReadPort("--mud-port", 17779);
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "InsectSpace", "LocalMud", port.ToString(), "player-1.isp");
        try
        {
            int script = Array.IndexOf(args, "--mud-chapter");
            using var host = new MudHost(port, path, script < 0 ? null : Path.GetFullPath(args[script + 1]));
            var timer = Stopwatch.StartNew();
            double previous = 0;
            void Update()
            {
                double current = timer.Elapsed.TotalSeconds;
                host.Tick((float)(current - previous));
                previous = current;
            }
            if (!background)
            {
                Environment.ExitCode = GmTerminal.Run(host.ExecuteGm, args, $"本机角色服 · 127.0.0.1:{port}", Update);
                return;
            }
            Console.WriteLine($"LOCAL MUD · 127.0.0.1:{port} · player=1 · {path}");
            Console.WriteLine($"LOCAL_SERVER_READY pid={Environment.ProcessId}");
            while (true) { Update(); Thread.Sleep(5); }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SERVER_FAILED {ex.GetType().Name}: {ex.Message} · {path}");
            Environment.ExitCode = 1;
        }
        finally { GameFrameworkEntry.Shutdown(); }
        return;
    }
    var tables = new Tables(name => new ByteBuf(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", name + ".bytes"))));
    using var battle = BattleSession.CreateSmokeSession(new EmptyLocalInputSource());
    for (int frame = 0; frame < 20; frame++) battle.TryAdvance();
    if (!serve) Console.WriteLine($"SERVER_FOUNDATION_READY scenes={tables.TbWorldScene.DataList.Count} deterministicFrames={battle.Frame + 1}");
    if (args.Contains("--validate")) return;

    int tcpPort = ReadPort("--tcp-port", 7777);
    int kcpPort = ReadPort("--kcp-port", 7778);
    bool workshopMode = serve || args.Contains("--local-workshop");
    using var economy = args.Contains("--local-economy") || workshopMode ? new LocalEconomyHost(ReadPort("--economy-port", 7779), ReadPort("--economy-battle-port", 7780), workshopMode: workshopMode, moonlightBattlePort: ReadPort("--moonlight-battle-port", 7781)) : null;
    if (!serve && economy != null)
        Console.WriteLine($"LOCAL ECONOMY / IN-MEMORY / SIMULATED RECHARGE ONLY. TCP=127.0.0.1:{economy.Port}; resource KCP=127.0.0.1:{economy.Battle.Port}; moonlight KCP=127.0.0.1:{economy.Moonlight.Port}; local player=1, 100 YuanShi, 10 XianYuanShi. Restart loses data.");
    if (!serve && workshopMode) Console.WriteLine("LOCAL GU WORKSHOP: empty instance inventory; NPC purchases only. Legacy all-Gu fixture disabled. Server restart loses data.");
    var economyConsole = economy != null && args.Contains("--economy-console") ? new LocalEconomyConsole(economy) : null;
    var consoleCommands = new System.Collections.Concurrent.ConcurrentQueue<string>();
    if (economyConsole != null)
    {
        Console.WriteLine(economyConsole.Execute("help"));
        _ = Task.Run(() => { string line; while ((line = Console.ReadLine()) != null) consoleCommands.Enqueue(line); });
    }
    string token = Environment.GetEnvironmentVariable("INSECTSPACE_DEV_BATTLE_TOKEN") ?? "local-smoke-only";
    using var tcp = new TcpServerChannelProvider().CreateChannel("Lobby.Dev", new FoundationPacketCodec());
    using var kcp = new KcpServerChannelProvider(new KcpServerOptions
    {
        DriveMode = NetworkDriveMode.HostTick,
        AuthTokenValidator = (provided, _) => provided == token,
        MaxPendingSessions = 32,
        MaxSessions = 32
    }).CreateChannel("Battle.Dev", new FoundationPacketCodec());
    Configure(tcp);
    Configure(kcp);
    tcp.Start(IPAddress.Loopback, tcpPort);
    kcp.Start(IPAddress.Loopback, kcpPort);
    var clock = Stopwatch.StartNew();
    double last = clock.Elapsed.TotalSeconds;
    if (serve)
    {
        string mode = $"本机联调 127.0.0.1  ·  工作坊 TCP {economy.Port}  ·  KCP {economy.Battle.Port}/{economy.Moonlight.Port}" +
            $"\n诊断 TCP {tcpPort}  ·  KCP {kcpPort}";
        try { Environment.ExitCode = GmTerminal.Run(economy.Player, args, mode, Tick); }
        finally { GameFrameworkEntry.Shutdown(); }
        return;
    }
    Console.WriteLine($"LOCAL SMOKE ONLY. TCP=127.0.0.1:{tcpPort}, KCP=127.0.0.1:{kcpPort}. No account or game services.");
    bool stopping = false;
    if (background) Console.WriteLine($"LOCAL_SERVER_READY pid={Environment.ProcessId}");
    else Console.CancelKeyPress += (_, e) => { e.Cancel = true; stopping = true; };
    while (!stopping)
    {
        Tick();
        for (int i = 0; i < 16 && consoleCommands.TryDequeue(out string command); i++)
            Console.WriteLine(economyConsole.Execute(command));
        Thread.Sleep(5);
    }
    GameFrameworkEntry.Shutdown();

    void Tick()
    {
        double now = clock.Elapsed.TotalSeconds;
        float elapsed = (float)(now - last);
        last = now;
        tcp.Update(elapsed, elapsed);
        kcp.Update(elapsed, elapsed);
        economy?.Tick(elapsed);
    }

    void Configure(INetworkServerChannel channel)
    {
        channel.PacketReceived += (session, packet) =>
        {
            if (packet is FoundationPacket hello && hello.Message == "foundation.hello")
                session.Send(FoundationPacket.Create("foundation.ready"));
            else
                session.Close();
        };
        channel.Error += (_, code, _, _) => Console.Error.WriteLine($"{channel.Name}: {code}");
    }
    int ReadPort(string option, int fallback)
    {
        int index = Array.IndexOf(args, option);
        if (index < 0) return fallback;
        if (index + 1 >= args.Length || !int.TryParse(args[index + 1], out int port) || port < 1 || port > 65535)
            throw new ArgumentException("Invalid port: " + option);
        return port;
    }
}
