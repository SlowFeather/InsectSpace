using System.Text.Json;
using InsectSpace.Gameplay.Modules;
using InsectSpace.Cultivation;
using InsectSpace.Simulation;

static class MudTests
{
    public static IEnumerable<(string Name, Action Run)> Cases()
    {
        yield return ("mud.relationships-isolated-idempotent-and-snapshotted", Relationships);
        yield return ("mud.script-rejects-broken-edges-and-automatic-cycles", InvalidScript);
        yield return ("mud.script-drives-text-timing-commands-and-free-response", ScriptPlayback);
        yield return ("mud.registration-reacts-to-all-four-grades", GradeReactions);
        yield return ("mud.paced-narration-stops-at-decisions", Pacing);
        yield return ("mud.item-notices-follow-replies-once", ItemNotices);
        yield return ("mud.river-choices-survive-reload-without-changing-aptitude", RiverChoices);
        yield return ("mud.walking-requires-input-and-stops-at-server-limit", ServerWalk);
        yield return ("mud.skip-review-and-paused-menu", SkipAndReview);
        yield return ("mud.aptitude-presets-legacy-migration-and-bad-save", AptitudeSave);
        yield return ("mud.bilingual-commands-and-local-supplies", BilingualJourney);
        yield return ("mud.slash-shortcuts-preserve-dialogue-and-turns", Shortcuts);
        yield return ("mud.training-supplies-and-cooldown-queries", TrainingSupplies);
        yield return ("mud.trust-alone-does-not-unlock-companion", Branches);
        yield return ("mud.teacher-remembers-register-after-training", Review);
        yield return ("mud.presets-rebuild-and-cancel", Presets);
        yield return ("mud.progress-restores-chapter-relationships-and-event-ids", ProgressRestore);
        yield return ("mud.interrupted-trial-resumes-at-training", InterruptedTrial);
        yield return ("mud.new-journey-requires-confirmation", NewJourney);
        yield return ("mud.non-development-session-denies-jumps", NoJumps);
        yield return ("mud.battle-commands-retry-and-clean-exit", Battle);
    }

    private static MudScript LoadScript() => JsonSerializer.Deserialize<MudScript>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, MudScript.Address + ".json")),
        new JsonSerializerOptions { IncludeFields = true });

    private static MudChapter Story(NpcRelationshipStore store, MudScript script = null)
    {
        var chapter = new MudChapter(store);
        chapter.Initialize(script ?? LoadScript());
        return chapter;
    }

    private static void InvalidScript()
    {
        void Reject(Action<Dictionary<string, MudScene>> corrupt)
        {
            var script = LoadScript();
            corrupt(script.Scenes.ToDictionary(scene => scene.Id));
            try { script.Validate(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Invalid MUD script was accepted.");
        }
        Reject(s => s[MudChapter.Start].Next = "missing");
        Reject(s => s[MudChapter.Walk].Next = MudChapter.Walk);
        Reject(s => s[MudChapter.Crossing].Choices.Single(c => c.Command == "ford").Otherwise = null);
        Reject(s => s[MudChapter.Flow].Choices[0].Next = MudChapter.Registration);
        Reject(s => s[MudChapter.Flow].Lines.Single(b => b.ByPressure != null).ByPressure[1] = "{steps}");
        Reject(s => s[MudChapter.Sea].Lines[0].Text = "{sea}");
        Reject(s => s[MudChapter.Registration].Choices[0].Otherwise = null);
        Reject(s => s[MudChapter.Offer].Choices[0].Command = "renamed");
        Reject(s => s[MudChapter.Offer].Choices[0].Reply[0].DelayMs = -10);
        Reject(s => s[MudChapter.Start].Lines[0].Text = "{grade}");
        Reject(s => s[MudChapter.Start].Lines[0].Text = "{steps}");
        Reject(s => s[MudChapter.Offer].Choices[0].Next = MudChapter.Registration);
        Reject(s => s[MudChapter.Registration].Lines.Single(b => b.ByGrade != null).ByGrade = new[] { "甲" });
        Reject(s => s[MudChapter.Start].Next = MudChapter.Topic);
    }

    private static void ScriptPlayback()
    {
        var script = LoadScript();
        var scenes = script.Scenes.ToDictionary(s => s.Id);
        scenes[MudChapter.Start].Lines[0].DelayMs = 5200;
        scenes[MudChapter.Keepsakes].Choices[0].Text = "刻字的木牌";
        Array.Reverse(scenes[MudChapter.Offer].Choices);
        var chapter = Story(new NpcRelationshipStore(true), script);
        using var mud = new MudPrototypeSession(chapter, () => { }, () => { });
        Check(mud.DelayMilliseconds == 5200 && !mud.TickNarration(5) && mud.TickNarration(0.3f));
        Drain(mud);
        Check(mud.ChoiceAlias(0) == "token");
        Send(mud, "TOKEN", "想试试这月光蛊");
        Check(mud.Keepsake == "刻字的木牌" && chapter.Answer == "想试试这月光蛊");
        Check(mud.Transcript.Contains("【系统提示】获得 小包干粮 x 1、入典名牌 x 1、刻字的木牌 x 1"));
        Check(mud.Transcript.Last() == scenes[MudChapter.Topic].FreeResponse[0].Text);
        mud.Submit("jump 7");
        Check(chapter.Current == MudChapter.Wait && chapter.Companion.PromiseStatus(MudChapter.Promise) == PromiseState.Pending);
    }

    private static void GradeReactions()
    {
        var chapter = Story(new NpcRelationshipStore(true));
        chapter.LoadPreset(MudChapter.Registration);
        var progress = chapter.CaptureProgress();
        var variants = chapter.Scene.Lines.Single(b => b.ByGrade != null);
        for (int i = 0; i < 4; i++)
        {
            progress.aptitudeGrade = (AptitudeGrade)(i + 1);
            progress.stopStep = 10 * (i + 1);
            progress.seaPercent = 20 * (i + 1);
            chapter.LoadPreset(MudChapter.Awaken);
            var ceremony = chapter.CaptureProgress();
            ceremony.aptitudeGrade = progress.aptitudeGrade;
            ceremony.stopStep = progress.stopStep;
            ceremony.seaPercent = progress.seaPercent;
            chapter.RestoreProgress(ceremony);
            Check(chapter.Scene.Lines.Any(line => chapter.Read(line).Contains(new[] { "第十步", "第二十步", "第三十步", "第四十步" }[i])));
            chapter.RestoreProgress(progress);
            using var mud = new MudPrototypeSession(chapter, () => { }, () => { });
            Drain(mud);
            Check(mud.Transcript.Contains(variants.ByGrade[i]));
            Check(mud.StatusPanel.Contains(CultivationRules.GradeName(progress.aptitudeGrade) + "资质") &&
                  mud.StatusPanel.Contains("空窍容量 " + progress.seaPercent + "%"));
            Check(mud.Transcript.All(text => !text.Contains('{')));
        }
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

    private static void Pacing()
    {
        var story = Story(new NpcRelationshipStore());
        var repo = new MemoryProgressRepository();
        using var mud = new MudPrototypeSession(story, () => { }, () => { }, repo);
        Check(mud.StatusPanel == "林砚 · 未开窍    元石 0 枚\n背包  空");
        Check(mud.CanSkip && !mud.FreeReply && mud.Choices.Count == 0);
        long lines = mud.LinesWritten;
        Check(!mud.TickNarration(0.1f) && mud.LinesWritten == lines);
        Check(mud.TickNarration(30) && mud.LinesWritten == lines + 1);
        mud.Submit("1");
        Check(story.Current == MudChapter.Start && mud.CanSkip);
        Drain(mud);
        Check(story.Current == MudChapter.Keepsakes && mud.Choices.Count == 3 && !mud.TickNarration(60));
        Send(mud, "0", "99", "继续", "跳过", "3");
        Check(!mud.FreeReply && mud.StatusPanel.Contains("背包  小包干粮、入典名牌、细竹环"));
        Send(mud, "我想照亮夜路", "我还在考虑", "我等你");
        Check(mud.Keepsake == "细竹环" && story.Answer == "我想照亮夜路" && story.Current == MudChapter.Walk);
        Check(!mud.StatusPanel.Contains("资质") && !mud.StatusPanel.Contains("信任"));
        Drain(mud);
        Check(story.Current == MudChapter.Cave && mud.Choices.Count == 2 && !mud.TickNarration(60));
        Send(mud, "下水截住布鞋", "绕到下游走浅处", "一步跨过去", "一口气往前赶", "一口气往前赶", "再抢一步");
        Check(story.Current == MudChapter.Sea && !mud.OpenedAperture && !repo.Value.openedAperture);
        Drain(mud);
        Check(story.Current == MudChapter.Registration && mud.OpenedAperture && mud.Choices.Count == 2);
        Check(repo.Value.openedAperture && repo.Value.sceneId == MudChapter.Registration);
        Check(mud.Transcript.Any(s => s.Contains("河水到膝")) && mud.Transcript.Any(s => s.Contains("希望蛊")));
        Check(mud.Transcript.Count(s => s.StartsWith("我：")) == 8);
        Check(!mud.TickNarration(60) && story.Registrar.Trust == 0 && story.PreviewStones == 20);
        Send(mud, "帮忙收齐散页", "bag");
        Check(story.Current == MudChapter.Wait && story.Registrar.Trust == 1 && story.PreviewStones == 55);
        Check(mud.StatusPanel.Contains("细竹环 等 4 件") && !mud.StatusPanel.Contains("学堂报到帖"));
        Check(mud.Transcript.Last().Contains("学堂报到帖") && !mud.StatusPanel.Contains("蛊虫"));
        Send(mud, "先走一步");
        Drain(mud);
        Check(story.Current == MudChapter.Training && !mud.InBattle && !mud.TickNarration(60));
        Send(mud, "跳过", "继续");
        Check(!mud.InBattle && mud.Choices.Single() == "开始试招");
        mud.Submit("试招");
        Check(mud.InBattle && !mud.TickNarration(60) && mud.Battle.Frame == -1);
    }

    private static void ItemNotices()
    {
        const string prefix = "【系统提示】获得 ";
        static string[] Notices(MudPrototypeSession mud) => mud.Transcript.Where(t => t.StartsWith(prefix)).ToArray();
        foreach (string choice in new[] { "token", "pouch", "ring" })
        {
            var repo = new MemoryProgressRepository();
            var chapter = Story(new NpcRelationshipStore(true));
            using (var mud = new MudPrototypeSession(chapter, () => { }, () => { }, repo))
            {
                Send(mud, "0", "/b", "/l");
                Check(Notices(mud).Length == 0);
                var option = chapter.Scene.Choices.Single(c => c.Command == choice);
                mud.Submit(choice);
                if (choice == "token") Drain(mud);
                else mud.Submit("skip");
                string notice = prefix + "小包干粮 x 1、入典名牌 x 1、" + option.Text + " x 1";
                var lines = mud.Transcript.ToList();
                int position = lines.IndexOf(notice);
                Check(position > 0 && lines[position - 1] == chapter.Read(option.Reply.Last()));
                Check(lines[position + 1].StartsWith("〔石阶闲谈〕") && mud.FreeReply);
                Send(mud, "/b", "/l", "review", "/s");
                Check(Notices(mud).Single() == notice);
            }
            using var resumed = new MudPrototypeSession(Story(new NpcRelationshipStore(true)), () => { }, () => { }, repo);
            Drain(resumed);
            Check(resumed.FreeReply && Notices(resumed).Length == 0);
            Send(resumed, "jump 6", choice == "token" ? "register" : "help elder");
            resumed.Submit("skip");
            Check(Notices(resumed).Single() == prefix + "学堂报到帖 x 1");
            Send(resumed, "leave", "train", "retreat", "return");
            Check(resumed.GuLabel.Contains("借用") && Notices(resumed).Length == 1);
        }
    }

    private static void RiverChoices()
    {
        foreach (string rescue in new[] { "catch", "steady" })
        foreach (string route in new[] { "ford", "wade" })
        foreach (string effort in new[] { "push", "focus" })
        {
            var story = Story(new NpcRelationshipStore(true));
            story.LoadPreset(MudChapter.Cave);
            var save = story.CaptureProgress();
            save.aptitudeGrade = AptitudeGrade.Ding;
            save.stopStep = 15;
            save.seaPercent = 25;
            var repo = new MemoryProgressRepository { Value = save };
            using (var first = new MudPrototypeSession(story, () => { }, () => { }, repo))
            {
                Send(first, rescue);
                Drain(first);
                Check(story.Current == MudChapter.Crossing && !first.TickNarration(60));
                Check(first.Transcript.Any(t => t.Contains("二十四步，丙等")));
            }

            var resumed = Story(new NpcRelationshipStore());
            using var mud = new MudPrototypeSession(resumed, () => { }, () => { }, repo);
            Send(mud, "relations", route);
            Drain(mud);
            string path = route == "wade" ? "〔河心急流〕" : rescue == "catch" ? "〔白沙浅滩〕" : "〔青石边〕";
            Check(mud.Transcript.Any(t => t.Contains(path)));
            Check(!mud.TickNarration(60) && mud.ChoiceAlias(0) == "step" && resumed.FlowerSteps == 0);
            Send(mud, effort == "push" ? "stride" : "step");
            Drain(mud);
            if (effort == "focus")
            {
                Check(mud.Location == "浅水里" && !mud.TickNarration(60) && resumed.FlowerSteps == 0);
                Send(mud, "skip", "step");
                Check(mud.Location == "岸边" && !mud.TickNarration(60) && resumed.FlowerSteps == 0);
                Send(mud, "step");
                Drain(mud);
            }
            Check(resumed.Current == MudChapter.Bank && !mud.TickNarration(60) && resumed.FlowerSteps == 0);
            Send(mud, "press", "press");
            Drain(mud);
            Check(resumed.Current == MudChapter.Awaken && !mud.TickNarration(60));
            Check(mud.Transcript.Contains("第十五步。") && !mud.StatusPanel.Contains("资质"));
            Send(mud, effort);
            Drain(mud);
            Check(mud.Transcript.Any(t => t.Contains(effort == "push" ? "落回原处" : "一声脆响")));
            Check(resumed.Current == MudChapter.Registration && mud.StatusPanel.Contains("丁等资质  ·  空窍容量 25%"));
            Check(repo.Value.stopStep == 15 && resumed.PreviewStones == 20 && resumed.Companion.Trust == 0);
            Check(resumed.Companion.PromiseStatus(MudChapter.Promise) == PromiseState.Pending);
        }
    }

    private static void ServerWalk()
    {
        foreach (int limit in new[] { 10, 15, 29, 39, 49 })
        {
            var talent = new Aptitude((AptitudeGrade)(limit / 10), limit / 10 * 20 + 5, limit);
            var snapshot = new CultivationSnapshot(1, "local-home", 1, CultivationRules.Version, 1, MortalStage.Initial, talent);
            var story = Story(new NpcRelationshipStore(true));
            story.BindServerCeremony(snapshot);
            var repo = new MemoryProgressRepository();
            using (var first = new MudPrototypeSession(story, () => { }, () => { }, repo))
            {
                Send(first, "jump 4", "catch", "wade", "stride", "step", "skip", "continue", "/b", "/l");
                Check(story.Current == MudChapter.Flow && repo.Value.flowerSteps == 1);
                Check(first.Transcript.Last().Contains("第一步") && !first.TickNarration(60));
            }
            var resumed = Story(new NpcRelationshipStore(true));
            resumed.BindServerCeremony(snapshot);
            using var mud = new MudPrototypeSession(resumed, () => { }, () => { }, repo);
            Drain(mud);
            for (int i = 1; i < limit; i++)
            {
                Check(resumed.FlowerSteps == i && !mud.TickNarration(60) && !mud.OpenedAperture);
                mud.Submit("step");
            }
            Drain(mud);
            Check(resumed.Current == MudChapter.Awaken && !mud.OpenedAperture && !mud.TickNarration(60));
            Send(mud, "push");
            Drain(mud);
            Check(resumed.RevealedAptitude == talent && repo.Value.flowerSteps == 0);
            Send(mud, "new", "new confirm", "jump 4", "steady", "ford", "step", "stride", "press", "press", "focus");
            Drain(mud);
            Check(resumed.RevealedAptitude == talent);
            var altered = resumed.CaptureProgress();
            altered.seaPercent++;
            try { resumed.RestoreProgress(altered); throw new Exception("Local save changed a server result."); }
            catch (InvalidOperationException) { Check(resumed.RevealedAptitude == talent); }
        }
    }

    private static void SkipAndReview()
    {
        var story = Story(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        mud.Submit("跳转 3");
        mud.Submit("skip");
        mud.Submit("promise");
        mud.Submit("进度");
        Check(!mud.TickNarration(30) && story.Current == MudChapter.Walk);
        mud.Submit("取消");
        mud.Submit("continue");
        Check(mud.CanSkip && mud.Choices.Count == 0);
        mud.Submit("跳过");
        Check(story.Current == MudChapter.Cave && !mud.CanSkip && !mud.OpenedAperture);
        Send(mud, "跳过", "回顾");
        Check(mud.Transcript.Last().Contains("家主阁前") && story.Current == MudChapter.Cave);
        mud.Submit("2");
        mud.Submit("skip");
        Check(story.Current == MudChapter.Crossing && !mud.CanSkip && !mud.OpenedAperture);
        mud.Submit("1");
        mud.Submit("skip");
        Check(mud.Location == "青石边" && !mud.CanSkip && !mud.OpenedAperture);
        mud.Submit("1");
        mud.Submit("skip");
        Check(mud.Location == "浅水里" && !mud.CanSkip && !mud.OpenedAperture);
        mud.Submit("2");
        mud.Submit("skip");
        Check(story.Current == MudChapter.Bank && !mud.CanSkip && !mud.OpenedAperture);
        Send(mud, "press", "skip", "press");
        mud.Submit("skip");
        Check(story.Current == MudChapter.Awaken && !mud.CanSkip && !mud.OpenedAperture);
        Send(mud, "继续", "skip", "review");
        Check(mud.Transcript.Last().Contains("隔岸点名") && story.Current == MudChapter.Awaken);
        mud.Submit("1");
        mud.Submit("skip");
        Check(mud.OpenedAperture && story.Current == MudChapter.Registration && story.PreviewStones == 20);
        Check(!mud.CanSkip && mud.Choices.First() == "帮忙收齐散页");
        Send(mud, "跳过", "回顾");
        Check(mud.Transcript.Last().Contains("青铜海") && mud.Transcript.Last().Contains("死结"));
        Check(story.Current == MudChapter.Registration && story.Registrar.Trust == 0);
        Send(mud, "2", "等禾生", "一起走近路", "问他怎么练");
        Drain(mud);
        Check(story.Accompanied && story.Current == MudChapter.Training && !mud.InBattle);
    }

    private static void AptitudeSave()
    {
        var story = Story(new NpcRelationshipStore(true));
        story.LoadPreset(MudChapter.Awaken);
        var legacy = story.CaptureProgress();
        legacy.aptitudeGrade = AptitudeGrade.None;
        legacy.seaPercent = legacy.stopStep = 0;
        var repo = new MemoryProgressRepository { Value = legacy };
        string panel;
        using (var mud = new MudPrototypeSession(story, () => { }, () => { }, repo))
        {
            Check(mud.AutoSaving && !mud.OpenedAperture && !mud.StatusPanel.Contains("空窍容量"));
            var rolled = repo.Value.ReadAptitude();
            Check(rolled != null && story.Scene.Lines.All(line => !story.Read(line).Contains("{steps}")));
            mud.Submit("skip");
            Check(!mud.OpenedAperture);
            mud.Submit("focus");
            mud.Submit("skip");
            panel = mud.StatusPanel;
            Check(panel.Contains(CultivationRules.GradeName(rolled.Grade) + "资质") &&
                panel.Contains("空窍容量 " + rolled.SeaPercent + "%"));
            mud.Submit("jump 4");
            Check(!mud.OpenedAperture);
            Send(mud, "steady", "wade", "stride", "press", "press", "push");
            Drain(mud);
            Check(mud.StatusPanel == panel && repo.Value.stopStep == rolled.StopStep);
        }
        using (var restored = new MudPrototypeSession(Story(new NpcRelationshipStore()),
                   () => { }, () => { }, repo))
            Check(restored.StatusPanel == panel);
        repo.Value.seaPercent = 100;
        var invalid = repo.Value;
        using var blocked = new MudPrototypeSession(Story(new NpcRelationshipStore()),
            () => { }, () => { }, repo);
        Drain(blocked);
        Check(!blocked.AutoSaving && repo.Value == invalid);
    }

    private static void BilingualJourney()
    {
        var story = Story(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        mud.Submit("HeLp", terminal: true);
        Check(mud.Transcript.Last().Contains("元石 stones") && mud.Transcript.Last().Contains(":重载 :reload"));
        Send(mud, "stats", "look", "bag");
        Check(mud.Transcript.Last().Contains("元石  0 枚") && mud.GuLabel == "暂无");
        Check(mud.Transcript.Last().Contains("本机预览") && !mud.Transcript.Last().Contains("仙元石"));
        Send(mud, "CONTINUE", "pouch", "元石", "StOnEs", "gu", "行囊", "属性", "progress", "next");
        Check(mud.SelectingProgress && mud.FirstNumber == 6);
        Send(mud, "prev", "cancel", "relations", "save", "：安装", "jump", "attack");
        Check(mud.FreeReply && story.Answer == null && mud.Keepsake == "补过的布袋" && story.PreviewStones == 20);
        Send(mud, "My Answer", "promise", "CaTch", "FoRd", "StEp", "Stride", "Press", "pReSs", "FoCus");
        Drain(mud);
        Check(story.Answer == "My Answer" && story.Current == MudChapter.Registration && story.PreviewStones == 20);
        Send(mud, "help elder", "wait", "shortcut", "watch");
        Check(story.Current == MudChapter.Training && story.PreviewStones == 55 && story.HasPracticeGu);
        Send(mud, "new", "bag", "new confirm");
        Check(story.Current == MudChapter.Training);
        Send(mud, "new", "NEW   CONFIRM");
        Check(story.Current == MudChapter.Start && story.PreviewStones == 0 && !story.HasPracticeGu);
    }

    private static void Shortcuts()
    {
        var story = Story(new NpcRelationshipStore(true));
        var repo = new MemoryProgressRepository();
        using var mud = new MudPrototypeSession(story, () => { }, () => { }, repo);
        mud.Submit("/h", terminal: true);
        Check(mud.Transcript.Last().Contains("B 背包") && mud.Transcript.Last().Contains("Q 退出"));
        Check(mud.Transcript.Last().Contains("Z 杀招") && MudCommands.Resolve("/k", false) == "跳过");
        foreach (char key in "hbsgzwlq")
            Check(MudCommands.Resolve(key.ToString(), false) == MudCommands.Resolve("/" + key, false) &&
                  MudCommands.Resolve(char.ToUpperInvariant(key).ToString(), false) == MudCommands.Resolve("/" + key, false));
        Check(MudCommands.Resolve("/q", false) == "退出" && MudCommands.Resolve("/n", false) == "继续");
        Send(mud, "ring", "  ／B  ");
        Check(mud.Transcript.Last().Contains("细竹环") && mud.Transcript.Last().Contains("元石  20 枚"));
        Send(mud, "z", "／Z", "杀招", "moves");
        Check(mud.FreeReply && story.Answer == null && mud.Transcript.Last().Contains("尚未习得杀招"));
        Send(mud, "/s", "/r", "/v", "/l", "/w", "/g", "/b extra", "／oops", "/gg 1001", "/q now");
        Check(mud.FreeReply && story.Answer == null && repo.Value.sceneId == MudChapter.Topic &&
              mud.Transcript.Last().Contains("输入 H"));
        Send(mud, "/p", "/n", "/b");
        Check(mud.SelectingProgress && mud.FirstNumber == 6 && mud.Transcript.Last().Contains("细竹环"));
        Send(mud, "/x", "h", "S", "g", "w", "L", "b");
        Check(story.Answer == null && mud.FreeReply && mud.Transcript.Last().Contains("细竹环"));
        Send(mud, "blue");
        Check(story.Answer == "blue");
        Send(mud, "/J   10", "/a", "/m", "/b", "/g", "/s", "/w", "/m", "/bad");
        Check(mud.Battle.Frame == 20 && mud.Battle.MoonBladeCooldown == 60);
        Send(mud, "/d", "/f");
        Check(mud.Battle.Phase == MoonlightBattlePhase.Retreated);
    }

    private static void TrainingSupplies()
    {
        var repository = new MemoryProgressRepository();
        var story = Story(new NpcRelationshipStore(true));
        using (var mud = new MudPrototypeSession(story, () => { }, () => { }, repository))
        {
            Send(mud, "JUMP  c01s02.training", "attack", "blade", "stats", "行囊", "stones", "GU");
            Check(mud.Battle.Frame == 20 && mud.Battle.Resource == 80 && mud.Transcript.Last().Contains("冷却 60 帧"));
            Check(mud.StatusPanel.Contains("元石 55 枚") && mud.StatusPanel.EndsWith("\n蛊虫  月光蛊 ×1（借用）"));
            Send(mud, "Z");
            Check(mud.Transcript.Last().Contains("月光蛊（借用）  小光蛊（缺少）") &&
                mud.Battle.Frame == 20 && mud.Battle.Resource == 80 && mud.Battle.MoonBladeCooldown == 60);
            Send(mud, "rest", "蛊虫");
            Check(mud.Battle.Frame == 40 && mud.BladeStatus == "冷却 40 帧");
            Send(mud, "retreat", "retry", "retreat", "return", "inventory");
            Check(story.Current == MudChapter.Review && story.HasPracticeGu && !mud.InBattle);
        }
        using var resumed = new MudPrototypeSession(Story(new NpcRelationshipStore(true)),
            () => { }, () => { }, repository);
        Check(resumed.StatusPanel.Contains("元石 55 枚") && resumed.GuLabel.Contains("月光蛊"));
        Send(resumed, "wrist", "opening", "train");
        Check(resumed.InBattle && resumed.BladeStatus == "就绪");
        Send(resumed, "jump 2");
        Check(resumed.StatusPanel.Contains("元石 20 枚") && resumed.GuLabel == "暂无");
    }

    private static void Review()
    {
        var story = Story(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        Send(mud, "跳转 10", "撤退", "回到学堂");
        Check(mud.FreeReply && story.Current == MudChapter.Review);
        Send(mud, "总是看不准距离");
        Check(story.Current == MudChapter.Advice);
        Send(mud, "请教收势", "开始试招", "撤退", "回到学堂", "手腕不稳");
        Check(story.Current == MudChapter.Advice && story.Registrar.Trust == 1);
        Send(mud, "跳转 6", "先排队登记", "先走一步", "开始试招", "撤退", "回到学堂", "真元难控");
        Check(story.Current == MudChapter.Training && story.Registrar.Trust == 0);
    }

    private static void Branches()
    {
        var story = Story(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        Send(mud, "跳转 7", "等禾生");
        Check(story.Current == MudChapter.Trusted && story.Companion.Trust == 2 && story.Registrar.Trust == 1);
        Send(mud, "我走大路");
        Check(story.Current == MudChapter.Solo && !story.Accompanied);
        Send(mud, "跳转 3", "不敢保证", "steady", "wade", "stride", "press", "press", "push", "1", "招呼禾生");
        Check(story.Current == MudChapter.Solo && story.Companion.Trust == 2);
        Check(story.Companion.PromiseStatus(MudChapter.Promise) == PromiseState.None);
        Send(mud, "跳转 7", "先走一步");
        Check(story.Current == MudChapter.Solo && story.Companion.Trust == -1);
        Check(story.Companion.PromiseStatus(MudChapter.Promise) == PromiseState.Broken);
    }

    private static void Presets()
    {
        var story = Story(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        foreach (var target in story.Checkpoints)
        {
            mud.Submit("跳转 " + target.Id);
            Check(story.Current == target.Id && !mud.SelectingProgress);
        }
        Send(mud, "跳转 8", "跳转 8", "进度", "下一页", "不存在的节点");
        Check(mud.FirstNumber == 6 && mud.SelectingProgress && story.Companion.Trust == 2);
        mud.Submit("7");
        Check(story.Current == MudChapter.Wait && story.Companion.Trust == 0);
        Send(mud, "进度", "取消", "等禾生");
        Check(story.Current == MudChapter.Trusted);
        Send(mud, "进度", "1");
        Check(story.Current == MudChapter.Start && story.Answer == null && !mud.OpenedAperture && !story.Accompanied);
        Check(!story.Companion.Knows(MudChapter.Met) && story.Registrar.Trust == 0 && mud.Battle == null);
    }

    private static void NoJumps()
    {
        var story = Story(new NpcRelationshipStore());
        using var mud = new MudPrototypeSession(story, () => { }, () => { });
        Send(mud, "进度", "跳转 10", "测试进度", "跳转 c01s02.trusted-route", "/p", "/j 10");
        Check(!mud.CanSelectProgress && !mud.SelectingProgress && story.Current == MudChapter.Keepsakes);
        try { story.LoadPreset(MudChapter.Trusted); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Non-development session reset its story.");
    }

    private static void ProgressRestore()
    {
        var repository = new MemoryProgressRepository();
        var firstChapter = Story(new NpcRelationshipStore(true));
        using (var first = new MudPrototypeSession(firstChapter, () => { }, () => { }, repository))
            Send(first, "跳转 7", "等禾生");

        var restoredStore = new NpcRelationshipStore(true);
        var restoredChapter = Story(restoredStore);
        using var restored = new MudPrototypeSession(restoredChapter, () => { }, () => { }, repository);
        Check(restoredChapter.Current == MudChapter.Trusted);
        Check(restoredChapter.Companion.Trust == 2 &&
            restoredChapter.Companion.PromiseStatus(MudChapter.Promise) == PromiseState.Kept);
        Check(restoredChapter.Registrar.Trust == 1 && restoredChapter.Registrar.Knows(MudChapter.Register));
        Check(!restoredStore.ApplyTrustDelta("c01s01.reunion", MudChapter.Hesheng, 1));
        Check(restored.Transcript.Any(line => line.Contains("已载入本机进度")));
    }

    private static void InterruptedTrial()
    {
        var repository = new MemoryProgressRepository();
        using (var first = new MudPrototypeSession(Story(new NpcRelationshipStore(true)),
                   () => { }, () => { }, repository))
            Send(first, "跳转 10", "月刃");

        var resumed = new MudPrototypeSession(Story(new NpcRelationshipStore(true)),
            () => { }, () => { }, repository);
        Check(!resumed.InBattle && resumed.Location == "学堂木棚");
        Check(resumed.Transcript.Any(line => line.Contains("上次试招已中断")));
        resumed.Dispose();
    }

    private static void NewJourney()
    {
        var repository = new MemoryProgressRepository();
        var chapter = Story(new NpcRelationshipStore(true));
        using var mud = new MudPrototypeSession(chapter, () => { }, () => { }, repository);
        Send(mud, "跳转 7", "等禾生", "新旅程");
        Check(chapter.Current == MudChapter.Trusted && chapter.Companion.Trust == 2);
        Send(mud, "新旅程 确认");
        Check(chapter.Current == MudChapter.Start && chapter.Companion.Trust == 0);
        Check(repository.Exists && repository.Value.sceneId == MudChapter.Start);
    }

    private static void Battle()
    {
        int starts = 0, ends = 0;
        var story = Story(new NpcRelationshipStore(true));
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
        foreach (string command in commands)
        {
            Drain(mud);
            mud.Submit(command);
        }
    }

    private static void Drain(MudPrototypeSession mud)
    {
        int beats = 0;
        while (mud.CanSkip)
        {
            Check(++beats < 64 && mud.Choices.Count == 0 && !mud.FreeReply);
            Check(mud.TickNarration(10));
        }
    }

    private sealed class MemoryProgressRepository : IMudProgressRepository
    {
        public MudProgressComponent Value;
        public bool Exists => Value != null;
        public MudProgressComponent Load() => Value;
        public void Save(MudProgressComponent progress) { progress.Validate(); Value = progress; }
        public void Delete() => Value = null;
    }

    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new Exception("MUD assertion failed at line " + line);
    }
}
