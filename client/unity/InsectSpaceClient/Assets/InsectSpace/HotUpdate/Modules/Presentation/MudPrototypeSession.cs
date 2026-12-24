using System;
using System.Collections.Generic;
using InsectSpace.Simulation;

namespace InsectSpace.Gameplay.Modules
{
    internal sealed class MudPrototypeSession : IDisposable
    {
        public const int PageSize = 5;
        private readonly List<string> transcript = new List<string>();
        private readonly MudChapter chapter;
        private readonly Action beginEncounter;
        private readonly Action endEncounter;
        private int menuOffset = -1;
        private MudChapter.Scene skipped;
        private MoonlightBattleState battle;
        private long nextSequence;

        public MudPrototypeSession(MudChapter chapter, Action beginEncounter, Action endEncounter)
        {
            this.chapter = chapter ?? throw new ArgumentNullException(nameof(chapter));
            this.beginEncounter = beginEncounter ?? throw new ArgumentNullException(nameof(beginEncounter));
            this.endEncounter = endEncounter ?? throw new ArgumentNullException(nameof(endEncounter));
            Add("LOCAL MUD · 本次故事、关系和试招仅在本机保留，退出后清空。");
            ShowScene();
        }

        public IReadOnlyList<string> Transcript => transcript;
        public MoonlightBattleSnapshot Battle => battle?.Capture();
        public bool InBattle => battle != null && battle.Phase == MoonlightBattlePhase.Active;
        public bool CanSelectProgress => chapter.CanLoadPreset;
        public bool SelectingProgress => menuOffset >= 0;
        public bool CanSkip => !SelectingProgress && battle == null && chapter.Current.SkipTo != null;
        public bool FreeReply => !SelectingProgress && chapter.AcceptsReply;
        public string Location => SelectingProgress ? "测试进度" : InBattle ? "木棚试招" : chapter.Current.Name;
        public string Keepsake => chapter.Keepsake;
        public bool OpenedAperture => chapter.OpenedAperture;
        public string RelationshipLine => "禾生信任 " + chapter.Companion.Trust + " · " + PromiseLabel +
            "    家老信任 " + chapter.Registrar.Trust;

        private string PromiseLabel
        {
            get
            {
                switch (chapter.Companion.PromiseStatus(MudChapter.Promise))
                {
                    case PromiseState.Pending: return "待履约";
                    case PromiseState.Kept: return "已履约";
                    case PromiseState.Broken: return "已失约";
                    default: return "无约定";
                }
            }
        }

        public IReadOnlyList<string> Choices
        {
            get
            {
                if (SelectingProgress)
                {
                    var page = new List<string>();
                    for (int i = menuOffset; i < Math.Min(menuOffset + PageSize, MudChapter.Checkpoints.Length); i++)
                        page.Add(MudChapter.Checkpoints[i].Name);
                    return page;
                }
                if (battle == null) return chapter.Current.Options;
                if (!InBattle) return new[] { "再试一场", "回到学堂" };
                return new[] { "普攻", CanCast ? "月刃" : "调息", "撤退" };
            }
        }

        public int FirstNumber => SelectingProgress ? menuOffset + 1 : 1;
        public bool HasPreviousPage => menuOffset > 0;
        public bool HasNextPage => SelectingProgress && menuOffset + PageSize < MudChapter.Checkpoints.Length;
        private bool CanCast => battle.MoonBladeCooldown == 0 && battle.Resource >= battle.Rules.MoonBladeResourceCost;

        public void Submit(string command)
        {
            string value = command?.Trim();
            if (string.IsNullOrEmpty(value)) return;
            if (value.Length > 64 || value.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            { Add("一次只能说一句，最多 64 个字。"); return; }
            if (value == "属性" || value == "面板")
            { Add("角色属性 · 生命和真元为试招数值。开窍后的正式资质、元海和元石由服务器确认。"); return; }
            if (value == "关系" || value == "好感") { ShowRelationships(); return; }
            if (value == "进度" || value == "测试进度" || value.StartsWith("跳转", StringComparison.Ordinal))
            {
                if (!CanSelectProgress) { Add("当前版本未开放测试进度。"); return; }
                if (value.StartsWith("跳转", StringComparison.Ordinal)) { Jump(value.Substring(2).Trim()); return; }
                menuOffset = 0;
                Add("〔测试进度〕选择预设将重置本次剧情、关系和试招。取消可原样返回。");
                return;
            }
            if (SelectingProgress)
            {
                if (value == "取消" || value == "返回") { menuOffset = -1; Add("已返回 · " + Location); return; }
                if (value == "上一页" && HasPreviousPage) { menuOffset -= PageSize; return; }
                if (value == "下一页" && HasNextPage) { menuOffset += PageSize; return; }
                Jump(value);
                return;
            }
            if (value == "回顾")
            {
                if (skipped == null) Add("尚未跳过旁白。");
                for (var scene = skipped; scene?.SkipTo != null; scene = scene.SkipTo)
                    Add("〔回顾 · " + scene.Name + "〕" + scene.Text);
                return;
            }
            if (value == "跳过" || value == "skip")
            {
                if (!CanSkip) { Add(battle == null ? "这一步需要你亲自决定。" : "试招需手动操作。"); return; }
                skipped = chapter.Current;
                chapter.SkipNarration();
                Add("〔跳过旁白〕");
                ShowScene();
                return;
            }
            var choices = Choices;
            if (int.TryParse(value, out int number))
            {
                if (number < 1 || number > choices.Count) { Add("没有这个选项编号。"); return; }
                Choose(number - 1);
                return;
            }
            if (value == "继续" || value == "下一步")
            {
                if (choices.Count == 1 && chapter.Current != MudChapter.Training) Choose(0);
                else Add("请明确选择当前行动。");
                return;
            }
            if (InBattle && value == "月刃" && !CanCast) { Add("月刃尚未就绪。"); return; }
            if (value == "试招" && battle == null && chapter.Current == MudChapter.Training) value = "开始试招";
            for (int i = 0; i < choices.Count; i++)
                if (choices[i] == value) { Choose(i); return; }
            if (FreeReply) { AdvanceStory(0, value); return; }
            Add("未识别这条指令，当前进度未变。");
        }

        public void Choose(int index)
        {
            var options = Choices;
            if (index < 0 || index >= options.Count) return;
            if (SelectingProgress) { Jump(options[index]); return; }
            if (battle == null && chapter.Current != MudChapter.Training)
            {
                AdvanceStory(index, options[index]);
                return;
            }
            Add("你：" + options[index]);
            if (InBattle) Act(index);
            else if (index == 0) StartTraining();
            else
            {
                battle = null;
                chapter.ReturnFromTraining();
                ShowScene();
            }
        }

        private void AdvanceStory(int index, string text)
        {
            Add("你：" + text);
            string response = chapter.Advance(index, text);
            if (response != null) Add(response);
            ShowScene();
        }

        private void ShowScene() => Add("〔" + chapter.Current.Name + "〕" + chapter.Current.Text);

        private void ShowRelationships()
        {
            var npc = chapter.Companion;
            Add("禾生 · 信任 " + npc.Trust + " · 桥头之约 " + PromiseLabel + "\n已知信息：" +
                (npc.Knows(MudChapter.Family) ? "替家里送药" : "暂无") + (npc.Knows(MudChapter.Met) ? "、桥头碰面" : ""));
            Add("登记家老 · 信任 " + chapter.Registrar.Trust + "\n已知信息：" +
                (chapter.Registrar.Knows(MudChapter.Register) ? "你帮忙找齐了名册散页" : "暂无"));
        }

        private void Jump(string key)
        {
            for (int i = 0; i < MudChapter.Checkpoints.Length; i++)
            {
                var target = MudChapter.Checkpoints[i];
                if (key != (i + 1).ToString() && key != target.Name && key != target.Id) continue;
                if (InBattle) endEncounter();
                battle = null;
                skipped = null;
                menuOffset = -1;
                chapter.LoadPreset(target);
                transcript.Clear();
                Add("〔测试预设〕" + target.Id);
                ShowScene();
                if (target == MudChapter.Training) StartTraining();
                return;
            }
            Add("找不到该进度，原进度未变。");
        }

        private void StartTraining()
        {
            beginEncounter();
            battle = new MoonlightBattleState(1, MoonlightBattleRules.Default);
            nextSequence = 0;
            Add((chapter.Accompanied ? "禾生在旁边替你数招。" : "你独自在草人前站稳。") +
                "〔LOCAL 试招 · 无奖励〕");
        }

        private void Act(int index)
        {
            var before = Battle;
            MoonlightBattleCommandKind? kind = null;
            if (index == 2) kind = MoonlightBattleCommandKind.Retreat;
            else if (index == 1 && CanCast) kind = MoonlightBattleCommandKind.CastMoonBlade;
            int ticks = kind.HasValue ? 1 : 20;
            for (int tick = 0; tick < ticks && InBattle; tick++)
            {
                var commands = kind.HasValue
                    ? new[] { new MoonlightBattleCommand(1, nextSequence++, kind.Value) }
                    : Array.Empty<MoonlightBattleCommand>();
                if (!battle.Step(battle.Frame + 1, commands))
                    throw new InvalidOperationException("本地月光试招帧推进失败。");
            }
            var after = Battle;
            if (index != 2)
                Add("草人生命 " + before.MonsterHp + " → " + after.MonsterHp + "\n生命 " + before.PlayerHp +
                    " → " + after.PlayerHp + "    真元 " + before.Resource + " → " + after.Resource);
            if (InBattle) return;
            endEncounter();
            Add(after.Phase == MoonlightBattlePhase.Victory ? "草人倒下，试招完成。" :
                after.Phase == MoonlightBattlePhase.Defeat ? "你已力竭，家老叫停了试招。" : "你收住招式，退回木棚。");
        }

        public void Dispose()
        {
            if (InBattle) endEncounter();
            battle = null;
        }

        private void Add(string line)
        {
            if (transcript.Count == 100) transcript.RemoveAt(0);
            transcript.Add(line);
        }
    }
}
