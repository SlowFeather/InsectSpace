using InsectSpace.Gameplay.Modules;
using InsectSpace.Simulation;

static class MudTests
{
    public static IEnumerable<(string Name, Action Run)> Cases()
    {
        yield return ("mud.relationships-isolated-idempotent-and-snapshotted", Relationships);
        yield return ("mud.manual-replies-skip-and-required-actions", Manual);
        yield return ("mud.trust-alone-does-not-unlock-companion", Branches);
        yield return ("mud.teacher-remembers-register-after-training", Review);
        yield return ("mud.presets-rebuild-and-cancel", Presets);
        yield return ("mud.non-development-session-denies-jumps", NoJumps);
        yield return ("mud.battle-commands-retry-and-clean-exit", Battle);
    }

    private static void Relationships()
    {
        var store = new NpcRelationshipStore();
        var view = (INpcRelationships)store;
        Check(store.ApplyTrustDelta("a", "one", 2));
        Check(!store.ApplyTrustDelta("a", "one", 5));
        Check(store.ApplyTrustDelta("a", "two", -1));
        Check(store.RecordPromise("offer", "one", "first"));
        Check(store.RecordPromise("offer2", "one", "second"));
        var before = view.Capture("one");
        Check(store.ResolvePromise("meet", "one", "first", true));
        Check(!store.ResolvePromise("change", "one", "first", false));
        Check(store.LearnFact("fact", "one", "bridge"));
        var after = view.Capture("one");
        Check(before.PromiseStatus("first") == PromiseState.Pending && !before.Knows("bridge"));
        Check(after.PromiseStatus("first") == PromiseState.Kept && after.PromiseStatus("second") == PromiseState.Pending);
        Check(after.Trust == 2 && after.Knows("bridge"));
        Check(view.Capture("two").Trust == -1 && !view.Capture("two").Knows("bridge"));
    }

    private static void Manual()
    {
        var story = new MudChapter(new NpcRelationshipStore());
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        Send(mud, "属性", "关系", "随便输入", "0", "99");
        Check(story.Current == MudChapter.Start);
        Send(mud, "继续", "继续", "跳过");
        Check(story.Current == MudChapter.Keepsakes);
        Send(mud, "3", "我想照亮夜路", "我还在考虑");
        Check(mud.Keepsake == "细竹环" && story.Answer == "我想照亮夜路" && story.Current == MudChapter.Offer);
        Send(mud, "我等你", "跳过");
        Check(story.Current == MudChapter.Walk);
        Send(mud, "1", "跳过", "跳过", "回顾");
        Check(mud.Transcript.Last().Contains("希望蛊"));
        Check(story.Current == MudChapter.Crossing && !mud.OpenedAperture);
        Send(mud, "继续", "跳过");
        Check(story.Current == MudChapter.Awaken && !mud.OpenedAperture);
        Send(mud, "继续仪式", "2");
        Check(mud.OpenedAperture && story.Registrar.Trust == 0 && story.Current == MudChapter.Wait);
        Send(mud, "等禾生", "一起走近路", "问他怎么练", "跳过");
        Check(story.Accompanied && story.Current == MudChapter.Training && !mud.InBattle);
        Send(mud, "试招");
        Check(mud.InBattle);
    }

    private static void Review()
    {
        var story = new MudChapter(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        Send(mud, "跳转 10", "撤退", "回到学堂");
        Check(mud.FreeReply && story.Current == MudChapter.Review);
        Send(mud, "总是看不准距离");
        Check(story.Current == MudChapter.Advice);
        Send(mud, "请教收势", "开始试招", "撤退", "回到学堂", "手腕不稳");
        Check(story.Current == MudChapter.Advice && story.Registrar.Trust == 1);
        Send(mud, "跳转 6", "先排队登记", "先走一步", "去木棚", "开始试招", "撤退", "回到学堂", "真元难控");
        Check(story.Current == MudChapter.Training && story.Registrar.Trust == 0);
    }

    private static void Branches()
    {
        var story = new MudChapter(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        Send(mud, "跳转 7", "等禾生");
        Check(story.Current == MudChapter.Trusted && story.Companion.Trust == 2 && story.Registrar.Trust == 1);
        Send(mud, "我走大路");
        Check(story.Current == MudChapter.Solo && !story.Accompanied);
        Send(mud, "跳转 3", "不敢保证", "1", "跳过", "1", "1", "1", "招呼禾生");
        Check(story.Current == MudChapter.Solo && story.Companion.Trust == 2);
        Check(story.Companion.PromiseStatus(MudChapter.Promise) == PromiseState.None);
        Send(mud, "跳转 7", "先走一步");
        Check(story.Current == MudChapter.Solo && story.Companion.Trust == -1);
        Check(story.Companion.PromiseStatus(MudChapter.Promise) == PromiseState.Broken);
    }

    private static void Presets()
    {
        var story = new MudChapter(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        foreach (var target in MudChapter.Checkpoints)
        {
            mud.Submit("跳转 " + target.Id);
            Check(story.Current == target && !mud.SelectingProgress);
        }
        Send(mud, "跳转 8", "跳转 8", "进度", "下一页", "不存在的节点");
        Check(mud.FirstNumber == 6 && mud.SelectingProgress && story.Companion.Trust == 2);
        mud.Choose(1);
        Check(story.Current == MudChapter.Wait && story.Companion.Trust == 0);
        Send(mud, "进度", "取消", "等禾生");
        Check(story.Current == MudChapter.Trusted);
        Send(mud, "进度", "1");
        Check(story.Current == MudChapter.Start && story.Answer == null && !mud.OpenedAperture && !story.Accompanied);
        Check(!story.Companion.Knows(MudChapter.Met) && story.Registrar.Trust == 0 && mud.Battle == null);
    }

    private static void NoJumps()
    {
        var story = new MudChapter(new NpcRelationshipStore());
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        Send(mud, "进度", "跳转 10", "测试进度", "跳转 c01s02.trusted-route");
        Check(!mud.CanSelectProgress && !mud.SelectingProgress && story.Current == MudChapter.Start);
        try { story.LoadPreset(MudChapter.Trusted); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Non-development session reset its story.");
    }

    private static void Battle()
    {
        int starts = 0, ends = 0;
        var story = new MudChapter(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => starts++, () => ends++);
        Send(mud, "跳转 10", "不会", "跳过", "继续", "属性", "关系", "进度", "取消");
        Check(mud.Battle.Frame == -1 && starts == 1 && ends == 0);
        Send(mud, "普攻");
        Check(mud.Battle.Frame == 19);
        Send(mud, "月刃", "月刃");
        Check(mud.Battle.Frame == 20 && mud.Battle.Resource == 80 && mud.Battle.MoonBladeCooldown == 60);
        Send(mud, "撤退");
        Check(mud.Battle.Phase == MoonlightBattlePhase.Retreated && ends == 1);
        Send(mud, "再试一场");
        for (int i = 0; i < 25 && mud.InBattle; i++) mud.Submit("普攻");
        Check(mud.Battle.Phase == MoonlightBattlePhase.Victory && ends == 2);
        Send(mud, "再试一场", "跳转 1");
        Check(mud.Battle == null && starts == 3 && ends == 3);
        Send(mud, "跳转 10");
        mud.Dispose();
        Check(starts == 4 && ends == 4);
    }

    private static void Send(MudPrototypeSession mud, params string[] commands)
    {
        foreach (string command in commands) mud.Submit(command);
    }

    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new Exception("MUD assertion failed at line " + line);
    }
}
