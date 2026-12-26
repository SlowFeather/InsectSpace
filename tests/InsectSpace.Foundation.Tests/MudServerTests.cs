using System.Diagnostics;
using System.Text.Json;
using Framework;
using Framework.Network;
using InsectSpace.Gameplay.Modules;
using InsectSpace.Gameplay.Mud;
using InsectSpace.Server.Gm;
using InsectSpace.Server.Mud;

internal static class MudServerTests
{
    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new Exception($"MUD server assertion at line {line}.");
    }

    private static string NewPath() => Path.Combine(Path.GetTempPath(), "insectspace-" + Guid.NewGuid().ToString("N") + ".isp");

    public static void Journey()
    {
        string path = NewPath();
        GameFrameworkEntry.Shutdown();
        var manager = GameFrameworkEntry.GetModule<INetworkManager>();
        _ = new InsectSpace.Network.DesktopChannelFactory(manager);
        try
        {
            using (var host = new MudHost(0, path))
            using (var link = new MudServerLink(manager, host.Port))
            {
                Check(Play(host, link).Contains("未开窍"));
                Check(Play(host, link, "/j 10").Contains("未开放"));
                Check(Play(host, link, "/gs 99").Contains("未识别"));
                Check(Play(host, link, "new").Contains("无法由客户端清档"));
                Check(Gm(host, "/gs 8 @coins").Ok);
                Check(Gm(host, "/gg 1001 @first").Ok);
                Check(Gm(host, "/gi 30001 3 @food").Ok);
                foreach (var cmd in new[] { "token", "unsure", "promise", "steady", "ford", "step", "step", "step" })
                    Play(host, link, cmd);
                Check(Play(host, link, "step").Contains("第一步"));
                var status = Status(host);
                Check(status.GetProperty("flowerSteps").GetInt32() == 1 && !status.GetProperty("awakened").GetBoolean());
                Check(status.GetProperty("stopStep").GetInt32() == 0 && status.GetProperty("yuanShi").GetInt32() == 28);
                for (int i = 0; i < 40; i++) Check(Gm(host, "/b").Message.Contains("月兰花瓣 ×3"));
            }
            MudSave before;
            using (var store = new MudStore(path)) before = store.Load();
            using (var host = new MudHost(0, path))
            using (var link = new MudServerLink(manager, host.Port))
            {
                Check(Play(host, link).Contains("第一步"));
                Check(Gm(host, "/gs 8 @coins").Replayed && Gm(host, "/gg 1001 @first").Replayed);
                Check(Gm(host, "/gs 9 @coins").Code == "IdempotencyConflict");
                Check(Play(host, link, "/b").Contains("#1 月光蛊"));
                Play(host, link, "press");
                Check(Play(host, link, "press").Contains("开窍仪式"));
                Check(!Status(host).GetProperty("awakened").GetBoolean());
                string result = Play(host, link, "focus");
                var status = Status(host);
                Check(status.GetProperty("awakened").GetBoolean() && status.GetProperty("stopStep").GetInt32() == before.Progress.stopStep);
                Check(result.Contains($"空窍容量 {before.Progress.seaPercent}%") && result.Contains("近岸登记"));
                Play(host, link, "help elder");
                Check(Status(host).GetProperty("yuanShi").GetInt32() == 63);
                Check(Gm(host, "/gg 1002").Message.Contains("#2"));
            }
            using (var host = new MudHost(0, path))
            using (var link = new MudServerLink(manager, host.Port))
            {
                string resumed = Play(host, link);
                Check(resumed.Contains("桥头赴约") && resumed.Contains("元石 63 枚") && resumed.Contains("#2 小光蛊"));
                Check(Play(host, link, "/r").Contains("登记家老  信任 1"));
                Check(Gm(host, "awaken").Code == "AlreadyAwakened");
                Check(Status(host).GetProperty("sceneId").GetString() == MudChapter.Wait);
            }
        }
        finally { GameFrameworkEntry.Shutdown(); File.Delete(path); File.Delete(path + ".lock"); }
    }

    private static JsonElement Status(MudHost host) => (JsonElement)Gm(host, "/s").Data;

    public static void Reload()
    {
        string path = NewPath();
        string script = path + ".json";
        var options = new JsonSerializerOptions { IncludeFields = true };
        var content = JsonSerializer.Deserialize<MudScript>(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, MudScript.Address + ".json")), options);
        try
        {
            File.WriteAllBytes(script, JsonSerializer.SerializeToUtf8Bytes(content, options));
            using var store = new MudStore(path);
            using var player = new MudPlayer(store, script);
            var first = player.Open();
            Check(first.Delay > 0);
            player.Submit("skip");
            player.Submit("ring");
            Check(player.Stones == 20);
            content.Scenes.Single(s => s.Id == MudChapter.Topic).Lines[0].Text = "服务端重载测试";
            File.WriteAllBytes(script, JsonSerializer.SerializeToUtf8Bytes(content, options));
            Check(player.Open().Text.Contains("服务端重载测试"));
            Check(player.Stones == 20 && player.Chapter.Current == MudChapter.Topic);
            var saved = File.ReadAllBytes(path);
            File.WriteAllText(script, "{}");
            try { player.Open(); throw new Exception("Invalid chapter accepted."); }
            catch (InvalidOperationException) { }
            Check(saved.SequenceEqual(File.ReadAllBytes(path)));
        }
        finally { File.Delete(path); File.Delete(path + ".lock"); File.Delete(script); }
    }

    private static GmReply Gm(MudHost host, string command)
    {
        var task = GmPipe.Send(host.Port, command);
        while (!task.IsCompleted) { host.Tick(0.002f); Thread.Sleep(2); }
        return task.GetAwaiter().GetResult();
    }

    private static string Play(MudHost host, MudServerLink link, string command = null)
    {
        var timer = Stopwatch.StartNew();
        if (command != null) link.Submit(command);
        string output = "";
        while (timer.ElapsedMilliseconds < 10000)
        {
            host.Tick(0.002f);
            GameFrameworkEntry.Update(0.002f, 0.002f);
            string text = link.Poll(0.002f);
            if (text == null) { Thread.Sleep(2); continue; }
            output += text + "\n";
            if (link.Delay == 0) return output;
            link.Submit("continue");
        }
        throw new TimeoutException("MUD response: " + command);
    }

    public static void Guards()
    {
        var codec = new MudPacketCodec();
        var input = MudPacket.Create(MudKind.Command, 4, "走一步");
        Check(codec.Encode(input, out var bytes));
        ReferencePool.Release(input);
        var packet = (MudPacket)codec.Decode(bytes, 0, bytes.Length, out _);
        Check(packet.Sequence == 4 && packet.Text == "走一步");
        ReferencePool.Release(packet);
        Check(codec.Decode(bytes, 0, bytes.Length - 1, out _) == null);
        bytes[0]++;
        Check(codec.Decode(bytes, 0, bytes.Length, out _) == null);
        foreach (var invalid in new[] { MudPacket.Create(MudKind.Command, 0, "1"), MudPacket.Create(MudKind.Open, 0, "/gs 99"),
            MudPacket.Create(MudKind.Command, 2, "x\ny"), MudPacket.Create(MudKind.Command, 1, new string('x', 66)) })
        {
            Check(!codec.Encode(invalid, out _));
            ReferencePool.Release(invalid);
        }
        string path = NewPath();
        try
        {
            using var store = new MudStore(path);
            try { using var second = new MudStore(path); throw new Exception("Second writer accepted."); }
            catch (IOException) { }
            File.WriteAllText(path, "broken");
            try { using var player = new MudPlayer(store); throw new Exception("Damaged save accepted."); }
            catch (InvalidDataException) { }
            Check(File.ReadAllText(path) == "broken");
        }
        finally { File.Delete(path); File.Delete(path + ".lock"); }
    }
}
