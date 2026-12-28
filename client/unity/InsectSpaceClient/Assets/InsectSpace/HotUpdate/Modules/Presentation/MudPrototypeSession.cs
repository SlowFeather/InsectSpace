using System;
using System.Collections.Generic;
using InsectSpace.Cultivation;
using InsectSpace.Simulation;

namespace InsectSpace.Gameplay.Modules
{
    internal interface IMudCharacter
    {
        string RankLabel { get; }
        long Stones { get; }
        string[] Items { get; }
        string[] Gu { get; }
        bool OwnsGu(int definitionId);
    }

    internal sealed class MudPrototypeSession : IDisposable
    {
        public const int PageSize = 5;
        private const string Obtained = "【系统提示】获得 ";
        private readonly List<string> transcript = new List<string>();
        private readonly MudChapter chapter;
        private readonly Action beginEncounter;
        private readonly Action endEncounter;
        private readonly IMudProgressRepository progressRepository;
        private readonly MoonlightBattleRules training;
        private readonly IMudCharacter character;
        private int menuOffset = -1;
        private readonly Queue<MudBeat> pending = new Queue<MudBeat>();
        private readonly List<string> skipped = new List<string>();
        private float remainingSeconds;
        private MoonlightBattleState battle;
        private long nextSequence;
        private bool storageBlocked;
        private bool newJourneyPending;
        private string lastSaveError;

        public MudPrototypeSession(MudChapter chapter, Action beginEncounter, Action endEncounter,
            IMudProgressRepository progressRepository = null, MoonlightBattleRules trainingRules = null,
            IMudCharacter character = null)
        {
            this.chapter = chapter ?? throw new ArgumentNullException(nameof(chapter));
            this.beginEncounter = beginEncounter ?? throw new ArgumentNullException(nameof(beginEncounter));
            this.endEncounter = endEncounter ?? throw new ArgumentNullException(nameof(endEncounter));
            this.progressRepository = progressRepository;
            this.character = character;
            training = trainingRules ?? MoonlightBattleRules.Default;
            bool loaded = false;
            bool interruptedTrial = false;
            if (progressRepository != null)
            {
                try
                {
                    if (progressRepository.Exists)
                    {
                        var progress = progressRepository.Load();
                        chapter.RestoreProgress(progress);
                        interruptedTrial = progress.interruptedTrial;
                        loaded = true;
                    }
                }
                catch (Exception)
                {
                    storageBlocked = true;
                }
            }
            if (character != null)
                Add("服务端进度 · " + chapter.Scene.Name);
            else if (loaded)
                Add("已载入本机进度 · " + chapter.Scene.Name);
            else if (storageBlocked)
                Add("本机存档无法读取，旧文件已保留。输入“新旅程”，再输入“新旅程 确认”才会替换。");
            else
                Add(progressRepository == null ? "新旅程" : "新旅程 · 本机自动存档");
            if (interruptedTrial)
                Add("上次试招已中断，可输入“试招 / train”重新开始。");
            ShowScene();
            SaveProgress();
        }

        public IReadOnlyList<string> Transcript => transcript;
        public long LinesWritten { get; private set; }
        public MoonlightBattleSnapshot Battle => battle?.Capture();
        public bool InBattle => battle != null && battle.Phase == MoonlightBattlePhase.Active;
        public bool CanSelectProgress => character == null && chapter.CanLoadPreset;
        public bool SelectingProgress => menuOffset >= 0;
        public bool CanSkip => !SelectingProgress && battle == null && (pending.Count > 0 || chapter.Scene.Automatic);
        public int DelayMilliseconds { get; private set; }
        public bool FreeReply => !SelectingProgress && !CanSkip && chapter.Scene.FreeReply;
        public string Location => SelectingProgress ? "测试进度" : InBattle ? "木棚试招" : chapter.Scene.Name;
        public string Keepsake => chapter.Keepsake;
        public bool OpenedAperture => chapter.OpenedAperture;
        public bool ServerCeremony => chapter.ServerCeremony;
        public MoonlightBattleRules PracticeRules => chapter.HasPracticeGu ? training : null;
        private long Stones => character?.Stones ?? chapter.PreviewStones;
        public string GuLabel
        {
            get
            {
                var gu = new List<string>(character?.Gu ?? Array.Empty<string>());
                if (chapter.HasPracticeGu) gu.Add("月光蛊 ×1（借用）");
                return gu.Count == 0 ? "暂无" : string.Join("、", gu);
            }
        }
        public string StatusPanel
        {
            get
            {
                var talent = chapter.RevealedAptitude;
                string rank = talent == null ? "未开窍" : "一转初阶  ·  " +
                    CultivationRules.GradeName(talent.Grade) + "资质  ·  空窍容量 " + talent.SeaPercent + "%";
                string gu = GuLabel;
                return Protagonist + " · " + (character?.RankLabel ?? rank) + "    元石 " + Stones + " 枚\n" +
                    FormatBag(3) + (gu != "暂无" ? "\n蛊虫  " + gu : "");
            }
        }

        private string FormatBag(int limit)
        {
            string[] items = character?.Items ?? chapter.BagItems;
            if (items.Length == 0) return "背包  空";
            return "背包  " + string.Join("、", items, 0, Math.Min(limit, items.Length)) +
                (items.Length > limit ? " 等 " + items.Length + " 件" : "");
        }
        public bool AutoSaving => character != null || (progressRepository != null && !storageBlocked && lastSaveError == null);
        public string SaveStatus => character != null ? "服务端自动存档。" :
            storageBlocked ? "本机存档无法读取或版本不兼容，原文件保留；确认新旅程后才能替换。" :
            lastSaveError ?? (progressRepository == null ? "本次会话未启用存档。" : "本机自动存档正常。");
        public string Protagonist => chapter.PlayerName;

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
                    for (int i = menuOffset; i < Math.Min(menuOffset + PageSize, CheckpointCount); i++)
                        page.Add(chapter.Checkpoints[i].Name);
                    return page;
                }
                if (CanSkip) return Array.Empty<string>();
                if (battle == null) return chapter.Scene.Options;
                if (!InBattle) return new[] { "再试一场", "回到学堂" };
                return new[] { "普攻", CanCast ? "月刃" : "调息", "撤退" };
            }
        }

        public string ChoiceAlias(int index)
        {
            if (SelectingProgress) return chapter.Checkpoints[menuOffset + index].Id;
            return battle == null ? chapter.Scene.Choices[index].Command : MudCommands.EnglishChoice(Choices[index]);
        }

        public int CheckpointCount => chapter.Checkpoints.Length;
        public int FirstNumber => SelectingProgress ? menuOffset + 1 : 1;
        public bool HasPreviousPage => menuOffset > 0;
        public bool HasNextPage => SelectingProgress && menuOffset + PageSize < CheckpointCount;
        private bool CanCast => battle.MoonBladeCooldown == 0 && battle.Resource >= battle.Rules.MoonBladeResourceCost;

        public void Submit(string command, bool terminal = false)
        {
            Process(command, terminal);
            SaveProgress();
        }

        private void Process(string command, bool terminal)
        {
            string value = command?.Trim();
            if (string.IsNullOrEmpty(value)) { newJourneyPending = false; return; }
            value = MudCommands.Resolve(value, SelectingProgress);
            bool confirm = newJourneyPending && value == "新旅程 确认";
            newJourneyPending = false;
            if (command.Length > 64 || command.IndexOfAny(new[] { '\r', '\n', '\u001b' }) >= 0)
            { Add("一次只能说一句，最多 64 个字。"); return; }
            // A mistyped shortcut must not become a permanent story reply.
            if (value.StartsWith("/", StringComparison.Ordinal))
            { Add("未识别这条快捷指令。输入 H 查看指令。"); return; }
            if (value == "帮助")
            {
                string help = character == null ? MudCommands.Help : MudCommands.PlayerHelp;
                Add(terminal ? help + MudCommands.TerminalHelp : help);
                return;
            }
            if (character != null && (value == "新旅程" || value == "新旅程 确认"))
            { Add("联机角色无法由客户端清档。"); return; }
            if (value == "存档") { Add("〔存档〕\n" + SaveStatus + "  当前节点：" + chapter.Scene.Name); return; }
            if (value == "新旅程 确认")
            {
                if (!confirm) { Add("请先输入“新旅程 / new”。"); return; }
                StartNewJourney();
                return;
            }
            if (value == "新旅程")
            {
                newJourneyPending = true;
                Add("这会清除本机故事和关系。输入“新旅程 确认”或“new confirm”清档，其他指令取消。");
                return;
            }
            if (value == "环顾")
            {
                if (SelectingProgress) Add("〔测试进度〕选择预设会替换本机进度。");
                else if (battle != null) ShowStats();
                else if (CanSkip) Add(Heading);
                else Add(SceneText);
                return;
            }
            if (value == "属性") { ShowStats(); return; }
            if (value == "行囊" || value == "元石" || value == "蛊虫") { ShowSupplies(value); return; }
            if (value == "杀招") { ShowKillerMoves(); return; }
            if (value == "关系") { ShowRelationships(); return; }
            if (value == "进度" || value.StartsWith("跳转", StringComparison.Ordinal))
            {
                if (!CanSelectProgress) { Add("当前版本未开放测试进度。"); return; }
                if (value.StartsWith("跳转", StringComparison.Ordinal)) { Jump(value.Substring(2).Trim()); return; }
                menuOffset = 0;
                Add("〔测试进度〕\n选择预设会替换本机故事、关系和试招。取消可原样返回。");
                return;
            }
            if (SelectingProgress)
            {
                if (value == "取消") { menuOffset = -1; Add("已返回 · " + Location); return; }
                if (value == "上一页") { if (HasPreviousPage) menuOffset -= PageSize; return; }
                if (value == "下一页") { if (HasNextPage) menuOffset += PageSize; return; }
                Jump(value);
                return;
            }
            if (value == "回顾")
            {
                if (skipped.Count == 0) Add("尚未跳过旁白。");
                else Add("〔回顾〕\n" + string.Join("\n", skipped));
                return;
            }
            if (value == "跳过")
            {
                if (!CanSkip) { Add(battle == null ? "这一步需要你亲自决定。" : "试招需手动操作。"); return; }
                SkipNarration();
                return;
            }
            if (CanSkip)
            {
                if (value == "继续") PlayNextBeat();
                else Add("旁白未完，请稍候或跳过。");
                return;
            }
            var choices = Choices;
            if (int.TryParse(value, out int number))
            {
                if (number < 1 || number > choices.Count) { Add("没有这个选项编号。"); return; }
                Choose(number - 1);
                return;
            }
            if (value == "继续")
            {
                Add("请明确选择当前行动。");
                return;
            }
            if (InBattle && !CanCast && MudCommands.Matches(value, "月刃")) { Add("月刃尚未就绪。"); return; }
            for (int i = 0; i < choices.Count; i++)
                if (value == choices[i] || value.Equals(ChoiceAlias(i), StringComparison.OrdinalIgnoreCase)) { Choose(i); return; }
            if (value == "上一页" || value == "下一页" || value == "取消" || value == "退出" ||
                value.StartsWith(":", StringComparison.Ordinal) || value.StartsWith("：", StringComparison.Ordinal) ||
                MudCommands.IsBattleAction(value))
            { Add("当前不可用。输入“环顾 / look”查看可选行动。"); return; }
            if (FreeReply) { AdvanceStory(0, value); return; }
            Add("未识别这条指令。输入“帮助 / help”查看指令，或“环顾 / look”重看选项。");
        }

        private void StartNewJourney()
        {
            try
            {
                progressRepository?.Delete();
            }
            catch (Exception)
            {
                newJourneyPending = false;
                Add("本机存档未能删除，原进度保留。");
                return;
            }
            if (InBattle) endEncounter();
            battle = null;
            skipped.Clear();
            menuOffset = -1;
            chapter.ResetForLocalJourney();
            transcript.Clear();
            storageBlocked = false;
            lastSaveError = null;
            newJourneyPending = false;
            Add("已开始新旅程 · 原本机进度已清除。");
            ShowScene();
        }

        private void SaveProgress()
        {
            if (progressRepository == null || storageBlocked) return;
            try
            {
                progressRepository.Save(chapter.CaptureProgress(InBattle));
                lastSaveError = null;
            }
            catch (Exception)
            {
                if (lastSaveError == null) Add("本机自动存档失败；当前运行进度仍在内存中。请检查目录权限或磁盘空间。");
                lastSaveError = "本机自动存档失败；当前运行进度仍在内存中。";
            }
        }

        private void Choose(int index)
        {
            var options = Choices;
            if (index < 0 || index >= options.Count) return;
            if (SelectingProgress) { Jump(options[index]); return; }
            if (battle == null && chapter.Current != MudChapter.Training)
            {
                AdvanceStory(index);
                return;
            }
            Add("我：" + options[index]);
            if (InBattle) Act(index);
            else if (index == 0) StartTraining();
            else
            {
                battle = null;
                chapter.ReturnFromTraining();
                ShowScene();
            }
        }

        private void AdvanceStory(int index, string reply = null)
        {
            var previousStage = chapter.Scene.Stage;
            bool moving = chapter.Current == MudChapter.Flow;
            int pressure = moving ? chapter.Pressure : -1;
            if (!moving) Add("我：" + (reply ?? chapter.Scene.Options[index]));
            var response = chapter.Advance(index, reply);
            if (moving && chapter.Current == MudChapter.Flow)
            {
                foreach (var beat in chapter.Scene.Lines)
                    if (beat.ByPressure?.Length != 4 || pressure != chapter.Pressure) Add(chapter.Read(beat));
                return;
            }
            ShowScene(response, chapter.BagItemsSince(previousStage));
        }

        internal void NotifyItem(string name, int quantity) => Add(Obtained + name + " x " + quantity);

        private string Heading => "〔" + chapter.Scene.Name + "〕";
        private string SceneText => Heading + "\n" + string.Join("\n", Array.ConvertAll(chapter.Scene.Lines, chapter.Read));

        private void QueueScene()
        {
            foreach (var beat in chapter.Scene.Lines) pending.Enqueue(beat);
        }

        private void ShowScene(MudBeat[] response = null, string[] acquired = null)
        {
            pending.Clear();
            if (response != null)
                foreach (var beat in response) pending.Enqueue(beat);
            // Play once after the choice reply, outside the scene text used by look and resume.
            if (acquired?.Length > 0)
                pending.Enqueue(new MudBeat
                {
                    Text = Obtained + string.Join("、", Array.ConvertAll(acquired, name => name + " x 1")),
                    DelayMs = 1500
                });
            QueueScene();
            PlayNextBeat();
        }

        private void PlayNextBeat()
        {
            if (pending.Count == 0)
            {
                chapter.AdvanceNarration();
                QueueScene();
            }
            var beat = pending.Dequeue();
            string text = chapter.Read(beat);
            Add(beat == chapter.Scene.Lines[0] ? Heading + "\n" + text : text);
            DelayMilliseconds = beat.DelayMs > 0 ? beat.DelayMs : Math.Min(3800, 850 + text.Length * 53);
            remainingSeconds = DelayMilliseconds / 1000f;
        }

        public bool TickNarration(float elapsedSeconds)
        {
            if (!CanSkip || (remainingSeconds -= elapsedSeconds) > 0) return false;
            var before = chapter.Current;
            PlayNextBeat();
            if (before != chapter.Current) SaveProgress();
            return true;
        }

        private void SkipNarration()
        {
            // Always deliver the entire decision scene, even if the player skipped the ceremony.
            if (chapter.Scene.Automatic)
            {
                while (pending.Count > chapter.Scene.Lines.Length) PlayNextBeat();
                skipped.Clear();
                while (chapter.Scene.Automatic)
                {
                    skipped.Add(SceneText);
                    chapter.AdvanceNarration();
                }
                pending.Clear();
                Add("〔跳过旁白〕");
                QueueScene();
            }
            while (pending.Count > 0) PlayNextBeat();
        }

        private void ShowStats()
        {
            var rules = battle?.Rules ?? training;
            Add("〔角色 · " + Protagonist + (character == null ? "〕\n" : " · 服务端〕\n") +
                StatusPanel + (chapter.HasPracticeGu ? "\n" +
                "试招  生命 " + (battle?.PlayerHp ?? rules.PlayerMaxHp) + "/" + rules.PlayerMaxHp +
                "  ·  真元 " + (battle?.Resource ?? rules.MaxResource) + "/" + rules.MaxResource + "\n" +
                "招式  普攻 " + rules.AutoAttackDamage + "  ·  " + rules.SkillName + " " + rules.MoonBladeDamage +
                "  ·  消耗 " + rules.MoonBladeResourceCost + " 真元" + (InBattle ? "  ·  " + BladeStatus : "") : ""));
        }

        private void ShowKillerMoves()
        {
            const int smallLightGuId = 1002;
            bool moonlight = character?.OwnsGu(training.MoonlightGuId) == true;
            bool smallLight = character?.OwnsGu(smallLightGuId) == true;
            string text = (character == null ? "〔杀招 · 本机预览〕" : "〔杀招 · 服务端〕") + "\n尚未习得杀招。";
            // A borrowed practice Gu can cast the single-Gu skill, not the combined move.
            if (moonlight || smallLight || chapter.HasPracticeGu)
            {
                string main = moonlight ? "持有" : chapter.HasPracticeGu ? "借用" : "缺少";
                text += "\n月刃杀招 · 配蛊  月光蛊（" + main + "）  小光蛊（" + (smallLight ? "持有" : "缺少") + "）";
            }
            Add(text);
        }

        private void ShowSupplies(string section)
        {
            string text = "〔" + section + (character == null ? " · 本机预览〕" : " · 服务端〕");
            if (section == "行囊") text += "\n" + FormatBag(int.MaxValue);
            if (section != "蛊虫") text += "\n元石  " + Stones + " 枚" +
                (character == null ? "  ·  教学进度，不计入正式钱包" : "");
            if (section == "蛊虫" || (section == "行囊" && GuLabel != "暂无"))
            {
                text += "\n蛊虫  " + GuLabel;
                if (!chapter.HasPracticeGu) text += character == null ? "  ·  到学堂木棚可借用月光蛊" : "";
                else
                {
                    var rules = battle?.Rules ?? training;
                    text += "\n招式  " + rules.SkillName + "  ·  伤害 " + rules.MoonBladeDamage +
                        "  ·  消耗 " + rules.MoonBladeResourceCost + " 真元  ·  冷却 " + rules.MoonBladeCooldownFrames + " 帧";
                    if (InBattle) text += "\n状态  " + BladeStatus;
                }
            }
            Add(text);
        }

        public string BladeStatus => battle == null || !InBattle ? "未试招" :
            battle.MoonBladeCooldown > 0 ? "冷却 " + battle.MoonBladeCooldown + " 帧" :
            CanCast ? "就绪" : "真元不足";

        private void ShowRelationships()
        {
            var npc = chapter.Companion;
            Add("〔人物关系〕\n禾生      信任 " + npc.Trust + "  ·  桥头之约 " + PromiseLabel + "\n已知信息：" +
                (npc.Knows(MudChapter.Family) ? "替家里送药" : "暂无") +
                (npc.Knows(MudChapter.Sandbar) ? "、捞鞋时探到白沙浅滩" : "") +
                (npc.Knows(MudChapter.Ledge) ? "、扶少年时获知青石边的落脚处" : "") +
                (npc.Knows(MudChapter.Met) ? "、桥头碰面" : ""));
            Add("登记家老  信任 " + chapter.Registrar.Trust + "\n已知信息：" +
                (chapter.Registrar.Knows(MudChapter.Register) ? Protagonist + "帮忙找齐了名册散页" : "暂无"));
        }

        private void Jump(string key)
        {
            if (string.IsNullOrEmpty(key)) { Add("用法：跳转 / jump <编号、名称或节点 ID>"); return; }
            if (key == "照窍石堂") key = MudChapter.Cave;
            for (int i = 0; i < CheckpointCount; i++)
            {
                var target = chapter.Checkpoints[i];
                if (key != (i + 1).ToString() && key != target.Name && !target.Id.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                if (InBattle) endEncounter();
                battle = null;
                skipped.Clear();
                menuOffset = -1;
                chapter.LoadPreset(target.Id);
                transcript.Clear();
                Add("〔测试预设〕" + target.Id);
                ShowScene();
                if (target.Id == MudChapter.Training) StartTraining();
                return;
            }
            Add("找不到该进度，原进度未变。");
        }

        private void StartTraining()
        {
            beginEncounter();
            battle = new MoonlightBattleState(1, training);
            nextSequence = 0;
            Add((chapter.Accompanied ? "禾生在旁边替我数招。" : "我独自在草人前站稳。") +
                (character == null ? "〔LOCAL 试招 · 无奖励〕" : "〔服务端试招 · 无奖励〕"));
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
                    throw new InvalidOperationException("月光试招帧推进失败。");
            }
            var after = Battle;
            if (index != 2)
                Add("草人生命 " + before.MonsterHp + " → " + after.MonsterHp + "\n生命 " + before.PlayerHp +
                    " → " + after.PlayerHp + "    真元 " + before.Resource + " → " + after.Resource);
            if (InBattle) return;
            endEncounter();
            Add(after.Phase == MoonlightBattlePhase.Victory ? "草人倒下，试招完成。" :
                after.Phase == MoonlightBattlePhase.Defeat ? "我已力竭，家老叫停了试招。" : "我收住招式，退回木棚。");
        }

        public void Dispose()
        {
            SaveProgress();
            if (InBattle) endEncounter();
            battle = null;
        }

        private void Add(string line)
        {
            if (transcript.Count == 100) transcript.RemoveAt(0);
            transcript.Add(line);
            LinesWritten++;
        }
    }
}
