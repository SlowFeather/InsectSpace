using System;

namespace InsectSpace.Gameplay.Modules
{
    internal sealed class MudChapter
    {
        public const string Hesheng = "npc.hesheng";
        public const string Elder = "npc.registrar";
        public const string Promise = "c01s01.meet-at-bridge";
        public const string Family = "family-errand";
        public const string Met = "met-at-bridge";
        public const string Register = "register-returned";

        internal sealed class Scene
        {
            public readonly string Id;
            public readonly string Name;
            public readonly string Text;
            public readonly string[] Options;
            public readonly Scene SkipTo;

            public Scene(string id, string name, string text, params string[] options)
            {
                Id = id;
                Name = name;
                Text = text;
                Options = options;
            }

            public Scene(string id, string name, string text, Scene skipTo)
                : this(id, name, text, "继续") { SkipTo = skipTo; }
        }

        public static readonly Scene Keepsakes = new Scene("c01s01.keepsake", "家中旧物",
            "长辈把干粮塞进你的行囊。“挑件旧物带上吧，往后住学堂了，也能有个念想。”", "旧木牌", "补过的布袋", "细竹环");
        public static readonly Scene Start = new Scene("c01s01.start", "雨后清晨",
            "雨刚停，檐下还滴着水。今天是开窍大典。门外传来长辈的声音：“醒了没？禾生已经在石阶上等你啦。”", Keepsakes);
        public static readonly Scene Topic = new Scene("c01s01.topic", "石阶闲谈",
            "禾生一手扶着路边的空酒坛，朝学堂门前的草人扬了扬下巴。“开窍以后，你想先养什么蛊？”",
            "还没想好", "得看养不养得起", "想保护家里人");
        public static readonly Scene Offer = new Scene("c01s01.hesheng", "桥头之约",
            "禾生拽了拽滑下肩的布包。“我得替家里送药，会晚些出来。大典散了，你肯在石桥等我吗？”", "我等你", "不敢保证");
        public static readonly Scene Walk = new Scene("c01s01.walk", "家主阁",
            "你们踏着湿石阶赶到家主阁。家老合上名册，转身举灯，领着众人走下地道。", "跟随家老入洞");
        public static readonly Scene Crossing = new Scene("c01s01.crossing", "地下浅河",
            "家老念到你的名字。“下一位，过河。踏上花海后，能走就继续走。”", "涉过浅河");
        public static readonly Scene Hope = new Scene("c01s01.hope", "希望蛊",
            "禾生低声说：“原来希望蛊真的这么亮。小时候听人说，人在最难的时候，心里也得留这么一点光。”", Crossing);
        public static readonly Scene Cave = new Scene("c01s01.cave", "月兰花海",
            "石壁尽头豁然开朗。浅河映着幽蓝的天光，对岸的月兰间升起细小的白点。", Hope);
        public static readonly Scene Awaken = new Scene("c01s01.awaken", "开窍仪式",
            "河水渐浅。光点落在肩头，每一步都比上一步更沉。家老在背后喊道：“再往前试试！”", "继续仪式");
        public static readonly Scene Registration = new Scene("c01s01.registration", "近岸登记",
            "元气挡住去路，你停下脚步，空窍初开。回到近岸，家老正在找登记册，几页纸被风吹到了你脚边。", "帮忙收齐散页", "先排队登记");
        public static readonly Scene Wait = new Scene("c01s01.wait", "桥头赴约",
            "散场了。你记起和禾生的约定。石桥边还空着，远处响起学堂的第一声钟。", "等禾生", "先走一步");
        public static readonly Scene NoPromise = new Scene("c01s01.unbound", "桥头偶遇",
            "你走到桥边，看见禾生正从药铺出来。远处响起学堂的第一声钟。", "招呼禾生", "独自赶路");
        public static readonly Scene Trusted = new Scene("c01s02.trusted-route", "禾生邀约",
            "禾生跑到你跟前，把空布包往肩上一甩。“你真等我了！我爹送药常走一条近路，穿过晒场就到学堂。一起？”", "一起走近路", "我走大路");
        public static readonly Scene Shortcut = new Scene("c01s02.shortcut", "晒场近路",
            "药架下传来破风声。禾生指给你看：“瞧，那人出手前先稳住了腕子。到了木棚，咱们也试试？”", "记下手势", "问他怎么练");
        public static readonly Scene Solo = new Scene("c01s02.solo-route", "沿街独行",
            "你独自绕过长街。学堂的第二声钟响了，木棚前还剩一张空蒲团。", "去木棚");
        public static readonly Scene Training = new Scene("c01s02.training", "学堂木棚",
            "家老拍了拍草人。“站稳了，先试一招。”", "开始试招");
        public static readonly Scene Review = new Scene("c01s02.review", "课后复盘",
            "家老在木棚外收拾名册，朝你点点头。“刚才练下来，哪一步最难？”", "手腕不稳", "真元难控");
        public static readonly Scene Advice = new Scene("c01s02.advice", "家老指点",
            "家老认出了你。“早上帮我拾纸的孩子，再留一会儿。我把刚才那一招拆开给你看。”", "请教起手", "请教收势");

        // These presets follow real decisions so they cannot grant unrelated flags or duplicate trust.
        public static readonly Scene[] Checkpoints = { Start, Topic, Offer, Cave, Awaken, Registration, Wait, Trusted, Solo, Training };
        private readonly NpcRelationshipStore relationships;
        public Scene Current { get; private set; } = Start;
        public string Keepsake { get; private set; } = "未选择";
        public string Answer { get; private set; }
        public bool OpenedAperture { get; private set; }
        public bool Accompanied { get; private set; }
        public bool CanLoadPreset => relationships.AllowTestReset;
        public bool AcceptsReply => Current == Topic || Current == Review;
        public NpcRelationshipSnapshot Companion => relationships.Capture(Hesheng);
        public NpcRelationshipSnapshot Registrar => relationships.Capture(Elder);

        public MudChapter(NpcRelationshipStore store)
        {
            relationships = store ?? throw new ArgumentNullException(nameof(store));
        }

        public void LoadPreset(Scene target)
        {
            if (Array.IndexOf(Checkpoints, target) < 0) throw new ArgumentException(nameof(target));
            relationships.ResetForLocalTest();
            Current = Start;
            Keepsake = "未选择";
            Answer = null;
            Accompanied = OpenedAperture = false;
            while (Current != target)
            {
                if (Current == Training) throw new InvalidOperationException("Unreachable preset " + target.Id);
                Advance(Current == Wait && target == Solo ? 1 : 0);
            }
        }

        public void SkipNarration()
        {
            while (Current.SkipTo != null) Current = Current.SkipTo;
        }

        public void ReturnFromTraining()
        {
            if (Current != Training) throw new InvalidOperationException("No training in progress.");
            Current = Review;
        }

        public string Advance(int choice, string reply = null)
        {
            if (choice < 0 || choice >= Current.Options.Length) throw new ArgumentOutOfRangeException(nameof(choice));
            bool first = choice == 0;
            if (Current.SkipTo != null) { Current = Current.SkipTo; return null; }
            if (Current == Keepsakes)
            {
                Keepsake = Current.Options[choice];
                Current = Topic;
                return "你把" + Keepsake + "收好，推门走向石阶。";
            }
            if (Current == Topic)
            {
                Answer = reply ?? Current.Options[choice];
                Current = Offer;
                return "禾生把你的话又念了一遍。“好，‘" + Answer + "’。等学堂放榜，我再问你一回。”";
            }
            if (Current == Offer)
            {
                relationships.LearnFact("c01s01.errand", Hesheng, Family);
                if (first) relationships.RecordPromise("c01s01.promise", Hesheng, Promise);
                else relationships.ApplyTrustDelta("c01s01.honest", Hesheng, 1);
                Current = Walk;
                return first ? "禾生笑了。“那就说定了，石桥见。” 〔桥头之约 · 待履行〕" : "“行，别为难自己。” 〔禾生信任 +1〕";
            }
            if (Current == Walk) Current = Cave;
            else if (Current == Crossing) Current = Awaken;
            else if (Current == Awaken) { OpenedAperture = true; Current = Registration; }
            else if (Current == Registration)
            {
                if (first)
                {
                    relationships.LearnFact("c01s01.pages", Elder, Register);
                    relationships.ApplyTrustDelta("c01s01.help", Elder, 1);
                }
                Current = Companion.PromiseStatus(Promise) == PromiseState.Pending ? Wait : NoPromise;
                return (first ? "“多亏你，名册齐了。” 〔家老信任 +1〕\n" : "") + "登记完毕。正式资质、元海比例与奖励待服务器确认。";
            }
            else if (Current == Wait || Current == NoPromise)
            {
                bool promised = Current == Wait;
                if (promised) relationships.ResolvePromise("c01s01.bridge", Hesheng, Promise, first);
                if (first) relationships.LearnFact("c01s01.meeting", Hesheng, Met);
                int delta = promised ? (first ? 2 : -1) : (first ? 1 : 0);
                relationships.ApplyTrustDelta("c01s01.reunion", Hesheng, delta);
                var npc = Companion;
                Current = npc.Trust >= 2 && npc.PromiseStatus(Promise) == PromiseState.Kept &&
                    npc.Knows(Family) && npc.Knows(Met) ? Trusted : Solo;
                if (promised) return first ? "你在桥头等到了禾生。〔已履约 · 禾生信任 +2〕" : "你没有等他。〔已失约 · 禾生信任 -1〕";
                return first ? "禾生冲你挥手。“我得先回趟家，学堂见！” 〔禾生信任 +1〕" : "你们擦肩而过。";
            }
            else if (Current == Trusted)
            {
                Accompanied = first;
                Current = first ? Shortcut : Solo;
            }
            else if (Current == Shortcut)
            {
                Current = Training;
                return first ? "你们沿着药架比划了一路。" : "禾生伸出掌心。“先托一碗水。腕子不抖，水就不会洒。”";
            }
            else if (Current == Solo) Current = Training;
            else if (Current == Review)
            {
                var teacher = Registrar;
                Current = teacher.Trust >= 1 && teacher.Knows(Register) ? Advice : Training;
                return Current == Advice ? "家老放下名册，打量了一下你的站姿。" :
                    "“记住刚才的感觉，下一回只练这一步。”家老转身招呼下一位学员。";
            }
            else if (Current == Advice)
            {
                Current = Training;
                return first ? "“别急着发力，先把肩放松。”家老轻轻按下你的肩。" :
                    "“草人倒了，手也别垂。留一口气，稳住脚跟。”";
            }
            else throw new InvalidOperationException("No story transition from " + Current.Id);
            return null;
        }
    }
}
