using System;
using System.Collections.Generic;
using InsectSpace.Cultivation;

namespace InsectSpace.Gameplay.Modules
{
    // Save IDs and gameplay effects are stable across edits to the chapter's prose.
    internal sealed class MudChapter
    {
        public const string Protagonist = "林砚";
        public string PlayerName { get; }
        public const string Hesheng = "npc.hesheng";
        public const string Elder = "npc.registrar";
        public const string Promise = "c01s01.meet-at-bridge";
        public const string Family = "family-errand";
        public const string Met = "met-at-bridge";
        public const string Sandbar = "found-sandbar", Ledge = "learned-stone-ledge";
        public const string Register = "register-returned";
        public const string Start = "c01s01.start", Keepsakes = "c01s01.keepsake", Topic = "c01s01.topic";
        public const string Offer = "c01s01.hesheng", Walk = "c01s01.walk", Cave = "c01s01.cave";
        public const string Crossing = "c01s01.crossing", Awaken = "c01s01.awaken";
        public const string Bank = "c01s01.bank", Flow = "c01s01.flow";
        public const string Sea = "c01s01.sea", Registration = "c01s01.registration";
        public const string Wait = "c01s01.wait", NoPromise = "c01s01.unbound";
        public const string Trusted = "c01s02.trusted-route", Solo = "c01s02.solo-route";
        public const string Training = "c01s02.training", Review = "c01s02.review", Advice = "c01s02.advice";

        internal const int DepartureStones = 20;
        internal const int RegistrationStones = 35;
        private readonly NpcRelationshipStore relationships;
        private Aptitude planned;
        private Aptitude Result => planned ?? (planned = DrawLocalAptitude());
        public bool ServerCeremony { get; private set; }
        public int FlowerSteps { get; private set; }
        public int Pressure => 4 * FlowerSteps / Result.StopStep;
        private Dictionary<string, MudScene> scenes;
        public bool Ready => scenes != null;
        public MudScene[] Checkpoints { get; private set; }
        public string Current { get; private set; } = Start;
        public MudScene Scene => scenes[Current];
        public string Keepsake { get; private set; } = "未选择";
        public string Answer { get; private set; }
        public bool OpenedAperture => Scene.Stage >= MudStage.Awakened;
        public Aptitude RevealedAptitude => OpenedAperture ? Result : null;
        public bool Accompanied { get; private set; }
        private bool Departed => Scene.Stage >= MudStage.Departed;
        private bool Registered => Scene.Stage >= MudStage.Registered;
        public int PreviewStones => !Departed ? 0 : DepartureStones + (Registered ? RegistrationStones : 0);
        public string[] BagItems => BagItemsSince(MudStage.Home);

        public string[] BagItemsSince(MudStage previous)
        {
            if (previous >= Scene.Stage) return Array.Empty<string>();
            var items = new List<string>(4);
            if (previous < MudStage.Departed && Departed)
            {
                items.Add("小包干粮");
                items.Add("入典名牌");
                items.Add(Keepsake);
            }
            if (previous < MudStage.Registered && Registered) items.Add("学堂报到帖");
            return items.ToArray();
        }

        public bool HasPracticeGu => Scene.Stage == MudStage.Practice;
        public bool CanLoadPreset => relationships.AllowTestReset;
        public NpcRelationshipSnapshot Companion => relationships.Capture(Hesheng);
        public NpcRelationshipSnapshot Registrar => relationships.Capture(Elder);

        public MudChapter(NpcRelationshipStore store, string playerName = Protagonist)
        {
            relationships = store ?? throw new ArgumentNullException(nameof(store));
            if (playerName == null || playerName.Length != 2) throw new ArgumentException(nameof(playerName));
            PlayerName = playerName;
        }

        public void BindServerCeremony(CultivationSnapshot snapshot)
        {
            if (planned != null || snapshot == null || !snapshot.Awakened ||
                snapshot.RulesVersion != CultivationRules.Version || snapshot.Aptitude.Grade > AptitudeGrade.Jia)
                throw new InvalidOperationException("Missing or incompatible MUD ceremony result.");
            BindServerPlan(snapshot.Aptitude);
        }

        public void BindServerPlan(Aptitude aptitude)
        {
            if (planned != null || aptitude == null || aptitude.Grade < AptitudeGrade.Ding || aptitude.Grade > AptitudeGrade.Jia)
                throw new InvalidOperationException("Invalid MUD ceremony plan.");
            planned = aptitude;
            ServerCeremony = true;
        }

        public void Initialize(MudScript script)
        {
            if (Ready || script == null) throw new InvalidOperationException("Invalid MUD initialization.");
            var nodes = script.Validate();
            Checkpoints = new MudScene[script.Presets.Length];
            for (int i = 0; i < Checkpoints.Length; i++) Checkpoints[i] = nodes[script.Presets[i]];
            scenes = nodes;
        }

        // This is a LOCAL preview. Online cultivation is resolved only by the server.
        private static Aptitude DrawLocalAptitude()
        {
            var rolls = new Random();
            return CultivationRules.DrawAptitude(rolls.Next(10000), rolls.Next(10), rolls.Next(20));
        }

        private const string Digits = "零一二三四五六七八九";
        private static string StepText(int step) => step < 10 ? Digits[step].ToString() :
            (step < 20 ? "" : Digits[step / 10].ToString()) + "十" +
            (step % 10 == 0 ? "" : Digits[step % 10].ToString());

        public string Read(MudBeat beat)
        {
            string text = beat.ByGrade?.Length == 4 ? beat.ByGrade[(int)Result.Grade - 1] : beat.Text;
            if (beat.ByPressure?.Length == 4)
                text = beat.ByPressure[Pressure];
            if (!text.Contains("{")) return text;
            text = text.Replace("{name}", PlayerName).Replace("{first}", PlayerName[0].ToString())
                .Replace("{last}", PlayerName[1].ToString());
            if (!text.Contains("{")) return text;
            int percent = Result.SeaPercent;
            string sea = Digits[percent / 10] + "成" + (percent % 10 == 0 ? '整' : Digits[percent % 10]);
            return text.Replace("{steps}", StepText(Result.StopStep)).Replace("{walked}", StepText(FlowerSteps))
                .Replace("{grade}", CultivationRules.GradeName(Result.Grade)).Replace("{sea}", sea);
        }

        public MudProgressComponent CaptureProgress(bool interruptedTrial = false) => new MudProgressComponent
        {
            sceneId = Current,
            keepsake = Keepsake,
            answer = Answer,
            openedAperture = OpenedAperture,
            aptitudeGrade = Result.Grade,
            seaPercent = Result.SeaPercent,
            stopStep = Result.StopStep,
            flowerSteps = FlowerSteps,
            accompanied = Accompanied,
            interruptedTrial = interruptedTrial,
            relationships = relationships.Export()
        };

        public void RestoreProgress(MudProgressComponent progress)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            progress.Validate();
            if (!scenes.TryGetValue(progress.sceneId, out var scene) ||
                progress.openedAperture != (scene.Stage >= MudStage.Awakened) ||
                (progress.flowerSteps > 0) != (progress.sceneId == Flow))
                throw new InvalidOperationException("Incompatible MUD scene progress.");
            var saved = progress.ReadAptitude();
            if (ServerCeremony && (saved == null || saved.Grade != Result.Grade ||
                saved.SeaPercent != Result.SeaPercent || saved.StopStep != Result.StopStep))
                throw new InvalidOperationException("MUD progress belongs to a different server ceremony.");
            relationships.Import(progress.relationships);
            Current = progress.sceneId;
            Keepsake = progress.keepsake;
            Answer = progress.answer;
            if (!ServerCeremony) planned = saved;
            FlowerSteps = progress.flowerSteps;
            Accompanied = progress.accompanied;
        }

        public void ResetForLocalJourney()
        {
            if (!ServerCeremony) planned = null;
            ResetStory();
        }

        private void ResetStory()
        {
            relationships.ResetForLocalJourney();
            Current = Start;
            Keepsake = "未选择";
            Answer = null;
            Accompanied = false;
            FlowerSteps = 0;
        }

        public void LoadPreset(string target)
        {
            if (!CanLoadPreset) throw new InvalidOperationException("Test progress reset is only available in a local development session.");
            if (!Array.Exists(Checkpoints, scene => scene.Id == target)) throw new ArgumentException(nameof(target));
            ResetStory();
            for (int i = 0; Current != target; i++)
            {
                if (Current == Training || i >= scenes.Count) throw new InvalidOperationException("Unreachable preset " + target);
                if (Scene.Automatic) AdvanceNarration();
                else
                {
                    string command = Current == Bank || Current == Flow ? "press" :
                        Current == Offer ? "promise" : Current == Registration ? "help elder" :
                        Current == Wait ? (target == Solo ? "leave" : "wait") : Current == Trusted ? "shortcut" : null;
                    Advance(command == null ? 0 : Array.FindIndex(Scene.Choices, choice => choice.Command == command));
                }
            }
        }

        public void AdvanceNarration()
        {
            if (!Scene.Automatic) throw new InvalidOperationException("A player decision is required.");
            Current = Scene.Next;
        }

        public void ReturnFromTraining()
        {
            if (Current != Training) throw new InvalidOperationException("No training in progress.");
            Current = Scene.Choices[0].Next;
        }

        public MudBeat[] Advance(int index, string reply = null)
        {
            if (index < 0 || index >= Scene.Options.Length || Current == Training || (reply != null && !Scene.FreeReply))
                throw new ArgumentOutOfRangeException(nameof(index));
            var choice = Scene.Choices[index];
            var response = reply == null ? choice.Reply : Scene.FreeResponse;
            bool primary = ApplyChoice(choice, reply);
            Current = primary ? choice.Next : choice.Otherwise;
            return response;
        }

        // Branches depend on stable commands and recorded facts, never on translated labels.
        private bool ApplyChoice(MudChoice choice, string reply)
        {
            switch (Current)
            {
                case Keepsakes:
                    Keepsake = choice.Text;
                    break;
                case Topic:
                    Answer = reply ?? choice.Text;
                    break;
                case Offer:
                    relationships.LearnFact("c01s01.errand", Hesheng, Family);
                    if (choice.Command == "promise") relationships.RecordPromise("c01s01.promise", Hesheng, Promise);
                    else relationships.ApplyTrustDelta("c01s01.honest", Hesheng, 1);
                    break;
                case Cave:
                    relationships.LearnFact("c01s01.rescue", Hesheng, choice.Command == "catch" ? Sandbar : Ledge);
                    break;
                case Crossing:
                    // Older saves have no rescue event. The sandbar is visible without the boy's advice.
                    return choice.Command != "ford" || !Companion.Knows(Ledge);
                case Bank:
                case Flow:
                    // A burst ends when the pressure changes. Only a player's stride moves the cursor.
                    int limit = Result.StopStep;
                    int midpoint = limit / 2;
                    FlowerSteps = choice.Command == "step" ? FlowerSteps + 1 :
                        FlowerSteps < midpoint ? midpoint : limit;
                    if (FlowerSteps < limit) return false;
                    FlowerSteps = 0;
                    return true;
                case Registration:
                    if (choice.Command == "help elder")
                    {
                        relationships.LearnFact("c01s01.pages", Elder, Register);
                        relationships.ApplyTrustDelta("c01s01.help", Elder, 1);
                    }
                    return Companion.PromiseStatus(Promise) == PromiseState.Pending;
                case Wait:
                case NoPromise:
                    bool promised = Current == Wait;
                    bool met = choice.Command == "wait" || choice.Command == "greet";
                    if (promised) relationships.ResolvePromise("c01s01.bridge", Hesheng, Promise, met);
                    if (met) relationships.LearnFact("c01s01.meeting", Hesheng, Met);
                    int delta = promised ? (met ? 2 : -1) : (met ? 1 : 0);
                    relationships.ApplyTrustDelta("c01s01.reunion", Hesheng, delta);
                    if (!promised || !met) return true;
                    var npc = Companion;
                    return npc.Trust >= 2 && npc.PromiseStatus(Promise) == PromiseState.Kept &&
                        npc.Knows(Family) && npc.Knows(Met);
                case Trusted:
                    Accompanied = choice.Command == "shortcut";
                    break;
                case Review:
                    var teacher = Registrar;
                    return teacher.Trust >= 1 && teacher.Knows(Register);
            }
            return true;
        }
    }
}
