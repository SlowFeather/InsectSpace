using InsectSpace.BattleEconomy;
using InsectSpace.Economy;
using InsectSpace.GuWorkshop;
using InsectSpace.Server.Economy;
using InsectSpace.Server.Gm;
using InsectSpace.Server.GuWorkshop;

static class GmTests
{
    public static IEnumerable<(string Name, Action Run)> Cases()
    {
        yield return ("gm.catalog-aliases-and-receipts", Grants);
        yield return ("gm.slash-shortcuts-and-grant-validation", Shortcuts);
        yield return ("gm.rejections-are-atomic", Rejects);
        yield return ("gm.battle-lock-and-session-isolation", Battle);
        yield return ("gm.workshop-revision-and-real-operations", Workshop);
        yield return ("gm.legacy-fixture-stays-separate", Legacy);
    }

    private static WorkshopSnapshot State(LocalPlayerServices p) =>
        p.Workshop.Snapshot(p.Principal, p.Cultivation.Snapshot(p.Principal));

    private static void Grants()
    {
        var p = new LocalPlayerServices(true);
        var gm = new LocalGmConsole(p);
        Check(gm.Execute("？").Message.Contains("give gu"));
        Check(gm.Execute("目录 月光").Message.Contains("1001"));
        Check(!gm.Execute("catalog gu").Message.Contains("30001"));
        Check(gm.Execute("发道具 月兰花瓣 10 @i").Ok);
        Check(gm.Execute("GIVE item 30001 10 @i").Replayed);
        Check(gm.Execute("give item 30001 9 @i").Code == "IdempotencyConflict");
        Check(gm.Execute("发蛊 月光蛊 2 @g").Ok);
        Check(gm.Execute("give gu 1001 2 @g").Replayed);
        Check(gm.Execute("give stones 20 @g").Code == "IdempotencyConflict");
        Check(gm.Execute("发元石 20 @s").Ok && gm.Execute("give stones 20 @s").Replayed);
        Check(gm.Execute("发放 小光蛊").Ok && gm.Execute("2").Message.Contains("#3"));
        var s = State(p);
        Check(s.Revision == 3 && s.Wallet.Equals(new StoneAmounts(120, 10)));
        Check(s.Materials.Single().Count == 10 && s.Inventory.Select(x => x.Id).SequenceEqual([1L, 2L, 3L]));
        Check(s.Inventory.All(x => !x.Refined) && p.Workshop.Catalog.ValidSnapshot(s));
    }

    private static void Shortcuts()
    {
        var p = new LocalPlayerServices(true, new Clock());
        var gm = new LocalGmConsole(p);
        Check(gm.Execute("/h").Message.Contains("/b 背包") && gm.Execute("/?").Code == "Help");
        Check(gm.Execute("/c 月光").Message.Contains("1001"));
        Check(gm.Execute("/GI 月华石 3").Ok && gm.Execute("／gg 1001 2 @G1").Ok);
        Check(gm.Execute("发蛊 月光蛊 2 @G1").Replayed && gm.Execute("/gs 17").Ok);
        Check(gm.Execute("  /B  ").Message == gm.Execute("bag").Message);
        Check(gm.Execute("/i").Message.Contains("月华石") && !gm.Execute("/i").Message.Contains("月光蛊"));
        Check(gm.Execute("/g").Message.Contains("月光蛊") && !gm.Execute("/g").Message.Contains("月华石"));
        Check(gm.Execute("/w").Message.Contains("元石 117") && gm.Execute("/s").Code == "Status");
        Check(gm.Execute("/b").Message.Contains("仙元石 10（模拟）") && !gm.Execute("/s").Message.Contains("客户端在线"));
        foreach (string line in new[] { "/b 2", "/gg", "/gi 1001", "/gs -1", "/gg 1001 3 @G1", "/q now", "/bad" })
            Check(!gm.Execute(line).Ok);
        Check(State(p).Inventory.Count == 2 && State(p).Wallet.YuanShi == 117 && gm.Execute("/q").Code == "Quit");
    }

    private static void Rejects()
    {
        var p = new LocalPlayerServices(true);
        var gm = new LocalGmConsole(p);
        foreach (string line in new[] { "give", "give gu", "give stones", "发道具 1001", "give gu 30001",
                     "发蛊 未配置", "give item 30001 -1", "give gu 1001 0", "give gu 1001 1 2",
                     "give stones 2147483648", "发蛊 1001 @", "give gu 1001\nquit", "give gu 1001 65" })
            Check(!gm.Execute(line).Ok);
        Check(State(p).Revision == 0 && State(p).Wallet.YuanShi == 100);
        Check(gm.Execute("发道具 月华石 9999").Ok);
        Check(gm.Execute("发道具 月华石").Code == "CapacityExceeded");
        Check(gm.Execute("give gu 1001 63").Ok);
        Check(gm.Execute("give gu 1002 2").Code == "CapacityExceeded");
        Check(gm.Execute("give gu 1002").Ok);
        var s = State(p);
        Check(s.Revision == 3 && s.Materials.Single().Count == 9999 && s.Inventory.Last().Id == 64);
    }

    private static void Battle()
    {
        var p = new LocalPlayerServices(true);
        var gm = new LocalGmConsole(p);
        Check(p.Service.BeginBattle(p.Principal, "", "test", new BattleResourceRules(30, 10, 50)) == EconomyResult.Ok);
        foreach (string line in new[] { "发元石 50", "发蛊 月光蛊 @x", "发道具 30001" })
            Check(gm.Execute(line).Code == "BattleActive");
        Check(State(p).Revision == 0 && State(p).Wallet.YuanShi == 100);
        Check(p.Service.SettleBattle(p.Principal, p.Service.Snapshot(p.Principal).ReserveId, "test") == EconomyResult.Ok);
        Check(gm.Execute("发蛊 月光蛊 @x").Ok && State(p).Inventory.Count == 1);
        Check(State(new LocalPlayerServices(true)).Inventory.Count == 0);
    }

    private sealed class Clock : IWorkshopClock { public long Seconds { get; set; } = 100; }
    private sealed class Roll : IWorkshopRandom { public int Next(int exclusiveMaximum) => 0; }
    private static void Workshop()
    {
        var clock = new Clock();
        var p = new LocalPlayerServices(true, clock, new Roll());
        var gm = new LocalGmConsole(p);
        var before = State(p);
        var stale = new WorkshopRequest(WorkshopCommand.Buy, 1, "before-grant", before.Revision,
            before.EconomyRevision, before.CatalogHash, 1002);
        Check(gm.Execute("give gu 1001").Ok);
        Check(p.Workshop.Handle(p.Principal, stale, p.Cultivation.Snapshot(p.Principal)).Result == WorkshopResult.RevisionConflict);
        Check(gm.Execute("refine 1").Code == "RankRequired");
        Check(gm.Execute("开窍").Ok && gm.Execute("awaken").Code == "AlreadyAwakened");
        Check(gm.Execute("炼化 #1").Ok && gm.Execute("equip 1").Ok && !gm.Execute("equip").Ok);
        clock.Seconds = State(p).Inventory.Single().FedUntil;
        Check(gm.Execute("gu").Message.Contains("休眠"));
        Check(gm.Execute("give item 30001 2").Ok && gm.Execute("喂养 1").Ok);
        var s = State(p);
        Check(s.Loadout.Single() == 1 && s.Inventory.Single().Refined && !s.Inventory.Single().DormantAt(clock.Seconds));
        Check(s.Materials.Single().Count == 1 && s.Wallet.YuanShi == 95);
        Check(gm.Execute("卸下").Ok && State(p).Loadout.Count == 0);
    }

    private static void Legacy()
    {
        var p = new LocalPlayerServices(false);
        Check(p.Workshop == null && p.Service.Snapshot(p.Principal).Wallet.Equals(new StoneAmounts(100, 10)));
        try { _ = new LocalGmConsole(p); }
        catch (ArgumentException) { return; }
        throw new Exception("GM should require the workshop fixture.");
    }

    private static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception("GM assertion failed at line " + line);
    }
}
