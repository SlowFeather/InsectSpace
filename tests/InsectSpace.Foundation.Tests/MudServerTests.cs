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
                var initial = Status(host);
                Check(!initial.GetProperty("clientConnected").GetBoolean());
                Check(initial.GetProperty("yuanShi").GetInt64() == 0 && initial.GetProperty("xianYuanShi").GetInt64() == 0);
                Check(initial.GetProperty("economyRevision").GetInt64() == 0);
                string name = initial.GetProperty("displayName").GetString();
                int uid = initial.GetProperty("uid").GetInt32();
                Check(name.Length == 2 && name != "林砚" && uid is >= 10_000_000 and < 100_000_000);
                string welcome = Play(host, link);
                Check(welcome.StartsWith($"〔{name} · UID：{uid}〕") && welcome.Contains($"{name} · 未开窍"));
                Check(welcome.Contains($"“{name}，") && !welcome.Contains("{name}"));
                Check(Status(host).GetProperty("clientConnected").GetBoolean());
                Check(Gm(host, "/s").Message.Contains("客户端在线"));
                Check(Play(host, link, "/b").Contains("背包  空"));
                Check(welcome.Contains("杀招 Z") && !welcome.Contains("元石 W"));
                Check(Play(host, link, "z").Contains("尚未习得杀招"));
                Check(Play(host, link, "/j 10").Contains("未开放"));
                Check(Play(host, link, "/gs 99").Contains("未识别"));
                Check(Play(host, link, "new").Contains("无法由客户端清档"));
                Check(Gm(host, "/gs 8 @coins").Ok);
                Check(Gm(host, "/gg 1001 @first").Ok);
                Check(Gm(host, "/gi 30001 3 @food").Ok);
                Check(Gm(host, "/gi 30001 3 @food").Replayed);
                Check(!Gm(host, "/gi 30001 9999").Ok);
                foreach (string command in new[] { "/b", "/w", "/s" })
                {
                    string text = Play(host, link, command);
                    var notices = text.Split('\n').Select(line => line.TrimEnd()).Where(line => line.StartsWith("【系统提示】"));
                    if (command == "/b")
                        Check(notices.SequenceEqual(new[] { "【系统提示】获得 月光蛊 x 1", "【系统提示】获得 月兰花瓣 x 3" }));
                    else Check(!notices.Any());
                    Check(text.Contains("服务端") && text.Contains("8 枚") && !text.Contains("仙元石"));
                    Check(!text.Contains("模拟") && !text.Contains("本机预览") && !text.Contains("教学进度"));
                    var gm = Gm(host, command);
                    Check(gm.Message.Contains("元石 8") && !gm.Message.Contains("仙元石") && !gm.Message.Contains("模拟"));
                    var wallet = (JsonElement)gm.Data;
                    Check(wallet.GetProperty("yuanShi").GetInt64() == 8 && wallet.GetProperty("xianYuanShi").GetInt64() == 0);
                }
                Check(Play(host, link, "/b").Contains("月兰花瓣 ×3"));
                Check(Play(host, link, "/g").Contains("#1 月光蛊"));
                Check(Play(host, link, "/v").Contains("服务端自动存档"));
                Check(Status(host).GetProperty("sceneId").GetString() == MudChapter.Keepsakes);
                string departure = Play(host, link, "token");
                Check(departure.Contains($"一面是个{name[0]}字，一面是个{name[1]}字") && departure.Contains($"阿{name[1]}，"));
                Check(Play(host, link, "B").Contains("旧木牌") && Play(host, link, "h").Contains("指令一览"));
                Check(Play(host, link, "Z").Contains("月光蛊（持有）  小光蛊（缺少）"));
                Check(Status(host).GetProperty("sceneId").GetString() == MudChapter.Topic);
                Check(departure.Contains("【系统提示】获得 小包干粮 x 1、入典名牌 x 1、旧木牌 x 1"));
                Check(!departure.Contains("月兰花瓣 x") && !departure.Contains("月光蛊 x"));
                foreach (var cmd in new[] { "unsure", "promise", "steady", "ford", "step", "step", "step" })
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
                string resume = Play(host, link);
                Check(resume.Contains("第一步") && resume.StartsWith($"〔{before.Identity.Name} · UID：{before.Identity.Uid}〕"));
                Check(Gm(host, "/gs 8 @coins").Replayed && Gm(host, "/gg 1001 @first").Replayed);
                Check(Gm(host, "/gs 9 @coins").Code == "IdempotencyConflict");
                string bag = Play(host, link, "/b");
                Check(bag.Contains("#1 月光蛊") && !bag.Contains("【系统提示】"));
                Play(host, link, "press");
                Check(Play(host, link, "press").Contains("开窍仪式"));
                Check(!Status(host).GetProperty("awakened").GetBoolean());
                string result = Play(host, link, "focus");
                var status = Status(host);
                Check(status.GetProperty("awakened").GetBoolean() && status.GetProperty("stopStep").GetInt32() == before.Progress.stopStep);
                Check(result.Contains($"空窍容量 {before.Progress.seaPercent}%") && result.Contains("近岸登记"));
                Check(result.Contains($"古月{before.Identity.Name}，元海"));
                string registration = Play(host, link, "help elder");
                Check(registration.Contains("【系统提示】获得 学堂报到帖 x 1") &&
                    registration.Contains($"倒印了半个{before.Identity.Name[1]}字"));
                Check(Status(host).GetProperty("yuanShi").GetInt32() == 63);
                Check(Gm(host, "/gg 1002").Message.Contains("#2"));
            }
            using (var host = new MudHost(0, path))
            using (var link = new MudServerLink(manager, host.Port))
            {
                string resumed = Play(host, link);
                Check(resumed.Contains("桥头赴约") && resumed.Contains("元石 63 枚") && resumed.Contains("#2 小光蛊"));
                Check(!resumed.Contains("【系统提示】"));
                Check(!resumed.Contains("仙元石") && Status(host).GetProperty("xianYuanShi").GetInt64() == 0);
                foreach (string command in new[] { "/b", "/w", "/s" })
                    Check(!Play(host, link, command).Contains("仙元石") && !Gm(host, command).Message.Contains("仙元石"));
                Check(Play(host, link, "/r").Contains("登记家老  信任 1"));
                Check(Play(host, link, "杀招").Contains("月光蛊（持有）  小光蛊（持有）"));
                Check(Gm(host, "awaken").Code == "AlreadyAwakened");
                Check(Status(host).GetProperty("sceneId").GetString() == MudChapter.Wait);
                foreach (var cmd in new[] { "wait", "shortcut", "watch" }) Play(host, link, cmd);
                Check(Play(host, link, "/t").Contains("服务端试招"));
                Check(Play(host, link, "/g").Contains("月光蛊 ×1（借用）"));
                Check(Status(host).GetProperty("guCount").GetInt32() == 2);
            }
        }
        finally { GameFrameworkEntry.Shutdown(); File.Delete(path); File.Delete(path + ".lock"); }
    }

    private static JsonElement Status(MudHost host) => (JsonElement)Gm(host, "/s").Data;

    public static void LegacyWallet()
    {
        string path = NewPath();
        string[] Backups() => Directory.GetFiles(Path.GetDirectoryName(path), Path.GetFileName(path) + ".v*-*.bak");
        static long ImmortalBalance(GmReply status) =>
            JsonSerializer.SerializeToElement(status.Data, JsonSerializerOptions.Web).GetProperty("xianYuanShi").GetInt64();
        try
        {
            using var store = new MudStore(path);
            using (var fresh = new MudPlayer(store))
            {
                Check(store.Load() is { Schema: 3, XianYuanShi: 0, WalletRevision: 0, Identity: not null });
                fresh.Open();
                fresh.Submit("skip");
                fresh.Submit("ring");
                Check(fresh.ExecuteGm("/gi 30001 3 @food").Ok);
            }
            var prior = store.Load();
            var legacy = prior with { Schema = 1, Identity = null, XianYuanShi = 10, WalletRevision = prior.WalletRevision + 1 };
            store.Commit(legacy with { Workshop = legacy.Workshop with { NextInstance = 0 } });
            var broken = File.ReadAllBytes(path);
            try { using var invalid = new MudPlayer(store); throw new Exception("Invalid inventory accepted."); }
            catch (InvalidDataException) { }
            Check(broken.SequenceEqual(File.ReadAllBytes(path)) && Backups().Length == 0);

            store.Commit(legacy);
            var original = File.ReadAllBytes(path);
            using (var player = new MudPlayer(store))
            {
                Check(original.SequenceEqual(File.ReadAllBytes(Backups().Single())));
                var migrated = store.Load();
                Check(migrated is { Schema: 3, XianYuanShi: 0, YuanShi: 20, Identity.Name: "林砚" } &&
                    migrated.WalletRevision == legacy.WalletRevision + 1);
                Check(migrated.Progress.sceneId == MudChapter.Topic && migrated.Progress.stopStep == prior.Progress.stopStep);
                Check(migrated.Progress.seaPercent == prior.Progress.seaPercent && migrated.Progress.keepsake == prior.Progress.keepsake);
                Check(player.ExecuteGm("/gi 30001 3 @food").Replayed);
                player.Open();
                player.Submit("skip");
                Check(player.Submit("/b").Text.Contains("月兰花瓣 ×3"));
                Check(!player.Submit("/w").Text.Contains("仙元石"));
                player.Close();
                var status = player.ExecuteGm("/s");
                Check(status.Message.Contains("客户端离线") && !status.Message.Contains("仙元石"));
                Check(ImmortalBalance(status) == 0);
            }
            var migratedBytes = File.ReadAllBytes(path);
            using (var reopened = new MudPlayer(store))
                Check(reopened.Stones == 20 && migratedBytes.SequenceEqual(File.ReadAllBytes(path)));

            foreach (var unrelated in new[] { legacy with { XianYuanShi = 12 }, legacy with { Schema = 2 } })
            {
                store.Commit(unrelated);
                var unchanged = File.ReadAllBytes(path);
                using var player = new MudPlayer(store);
                var status = player.ExecuteGm("/s");
                Check(ImmortalBalance(status) == unrelated.XianYuanShi);
                Check(!status.Message.Contains("仙元石") && player.Identity.Name == "林砚");
                Check(Backups().Any(file => file.Contains($".v{unrelated.Schema}-") && unchanged.SequenceEqual(File.ReadAllBytes(file))));
                var migrated = store.Load();
                Check(migrated.WalletRevision == unrelated.WalletRevision && migrated.Identity.Valid());
                using var again = new MudPlayer(store);
                Check(again.Identity == migrated.Identity && again.Open().Text.StartsWith($"〔林砚 · UID：{migrated.Identity.Uid}〕"));
            }
            Check(Backups().Length == 3);
            foreach (var identity in new MudIdentity[] { null, new("林砚", 1), new("坏\n", 12345678) })
            {
                store.Commit(prior with { Identity = identity });
                var unchanged = File.ReadAllBytes(path);
                try { using var invalid = new MudPlayer(store); throw new Exception("Invalid identity accepted."); }
                catch (InvalidDataException) { }
                Check(unchanged.SequenceEqual(File.ReadAllBytes(path)));
            }
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".lock");
            foreach (string backup in Backups()) File.Delete(backup);
        }
    }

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
            Check(first.Delay > 0 && first.Text.EndsWith("元石 0 枚\n背包  空"));
            Check(!first.Text.Contains("[1]") && !first.Text.Contains("空窍容量"));
            Check(!player.Submit("continue").Text.Contains("背包  "));
            Check(player.Submit("skip").Text.Contains("[1]"));
            var departure = player.Submit("ring");
            Check(departure.Delay > 0 && !departure.Text.Contains("[1]"));
            Check(departure.Text.EndsWith("元石 20 枚\n背包  小包干粮、入典名牌、细竹环"));
            Check(player.Stones == 20);
            content.Scenes.Single(s => s.Id == MudChapter.Topic).Lines[0].Text = "服务端重载测试";
            File.WriteAllBytes(script, JsonSerializer.SerializeToUtf8Bytes(content, options));
            var resumed = player.Open();
            Check(resumed.Text.Contains("服务端重载测试") && resumed.Text.Contains("元石 20 枚\n背包  "));
            Check(player.ExecuteGm("/gg 1001").Ok);
            var changed = player.Submit("continue");
            Check(changed.Delay > 0 && changed.Text.Contains("蛊虫  #1 月光蛊") && !changed.Text.Contains("[1]"));
            Check(!player.Submit("continue").Text.Contains("蛊虫  "));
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
