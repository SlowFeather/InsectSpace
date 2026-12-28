using System.Security.Cryptography;
using System.Text.Json;
using InsectSpace.Balance;
using InsectSpace.Config;
using InsectSpace.Cultivation;
using InsectSpace.Economy;
using InsectSpace.Gameplay.Modules;
using InsectSpace.GuWorkshop;
using InsectSpace.Server.Economy;
using InsectSpace.Server.Gm;
using InsectSpace.Server.GuWorkshop;
using Luban;

namespace InsectSpace.Server.Mud;

// This host has no battle escrow, login tickets or external payment endpoint. Only persist the
// business state reachable through story actions and the local operator's workshop commands.
internal sealed record MudSave(int Schema, long PlayerId, string Home, MudProgressComponent Progress,
    bool Awakened, int RulesVersion, long YuanShi, long XianYuanShi, long WalletRevision,
    WorkshopService.SavedInventory Workshop, Dictionary<string, LocalGmConsole.GrantReceipt> Grants,
    MudIdentity Identity = null);

// This is a display identity for the single-player development host, not a login or routing key.
internal sealed record MudIdentity(string Name, int Uid)
{
    private static readonly string[] Names =
    [
        "青砚", "怀川", "云岫", "行舟", "听澜", "知秋", "清越", "松言",
        "临渊", "景和", "疏桐", "长风", "砚溪", "竹青", "明川", "望舒"
    ];

    public static MudIdentity Create(bool legacy) => new(
        legacy ? MudChapter.Protagonist : Names[RandomNumberGenerator.GetInt32(Names.Length)],
        RandomNumberGenerator.GetInt32(10_000_000, 100_000_000));

    public bool Valid() => Uid is >= 10_000_000 and < 100_000_000 &&
        Name is { Length: 2 } && Name.All(c => c is >= '\u4e00' and <= '\u9fff');
}

internal sealed class MudPlayer : IMudCharacter, IDisposable
{
    private const int SaveSchema = 3;
    private readonly LocalPlayerServices player = new(workshopMode: true, storyMode: true);
    private readonly LocalGmConsole gm;
    private readonly MudStore store;
    private readonly string scriptPath;
    private readonly Simulation.MoonlightBattleRules training;
    private MudPrototypeSession session;
    private MudScreen screen;
    private EconomyPrincipal Principal => player.Principal;
    private CultivationSnapshot Growth => player.Cultivation.Snapshot(Principal);
    private WorkshopSnapshot State => player.Workshop.Snapshot(Principal, Growth);
    public MudChapter Chapter { get; private set; }
    public MudIdentity Identity { get; }
    public bool ClientConnected => session != null;
    public bool InTrial => session?.InBattle == true;
    public long Stones => State.Wallet.YuanShi;
    public string[] Items => Chapter.BagItems.Concat(State.Materials.Select(m =>
        $"{player.Workshop.Catalog.Items[m.Id].Name} ×{m.Count}")).ToArray();
    public bool OwnsGu(int definitionId) => State.Inventory.Any(g => g.DefinitionId == definitionId);
    public string[] Gu
    {
        get
        {
            var s = State;
            return s.Inventory.Select(g => $"#{g.Id} {player.Workshop.Catalog.Gu.Get(g.DefinitionId).Name}" +
                (g.Refined ? "（已炼化）" : "（未炼化）") + (s.Loadout.Contains(g.Id) ? " 已装备" : "") +
                (g.DormantAt(s.ServerSeconds) ? " 休眠" : "")).ToArray();
        }
    }
    public string RankLabel
    {
        get
        {
            var g = Growth;
            return !g.Awakened ? "未开窍" : CultivationRules.RankName(g.Rank) + CultivationRules.StageName(g.Stage) +
                $"  ·  {CultivationRules.GradeName(g.Aptitude.Grade)}资质  ·  空窍容量 {g.Aptitude.SeaPercent}%";
        }
    }

    private MudChapter LoadChapter()
    {
        var chapter = new MudChapter(new NpcRelationshipStore(), Identity.Name);
        chapter.Initialize(JsonSerializer.Deserialize<MudScript>(File.ReadAllBytes(scriptPath),
            new JsonSerializerOptions { IncludeFields = true }));
        return chapter;
    }

    public MudPlayer(MudStore store, string scriptPath = null)
    {
        this.store = store;
        gm = new LocalGmConsole(player) { Story = this };
        string root = AppContext.BaseDirectory;
        training = TrainingRules.From(new Tables(name => new ByteBuf(File.ReadAllBytes(Path.Combine(root, "Data", name + ".bytes")))));
        this.scriptPath = scriptPath ?? Path.Combine(root, MudScript.Address + ".json");
        var saved = store.Load();
        Identity = saved == null ? MudIdentity.Create(legacy: false) :
            saved.Schema is 1 or 2 ? MudIdentity.Create(legacy: true) : saved.Identity;
        if (Identity?.Valid() != true) throw new InvalidDataException("Invalid MUD identity.");
        Chapter = LoadChapter();
        if (saved == null)
        {
            Chapter.BindServerPlan(player.Cultivation.PrepareCeremony(Principal, null, null));
            Save();
            return;
        }
        if (saved.Schema is not (1 or 2 or SaveSchema) || saved.PlayerId != Principal.PlayerId || saved.Home != Principal.HomeRealmId ||
            saved.RulesVersion != CultivationRules.Version || saved.WalletRevision < 0 ||
            saved.YuanShi < 0 || saved.XianYuanShi < 0 || saved.Grants.Count > WorkshopService.MaxOperations ||
            (saved.Progress.openedAperture && !saved.Awakened))
            throw new InvalidDataException("Incompatible MUD profile.");

        var aptitude = saved.Progress.ReadAptitude() ?? throw new InvalidDataException("Missing ceremony plan.");
        Chapter.BindServerPlan(aptitude);
        Chapter.RestoreProgress(saved.Progress);
        var growth = saved.Awakened ? new CultivationSnapshot(Principal.PlayerId, Principal.HomeRealmId,
            1, saved.RulesVersion, 1, MortalStage.Initial, aptitude) : Growth;
        player.Cultivation.PrepareCeremony(Principal, aptitude, growth);
        // The only source of immortal stones on the v1 story host was one simulated order.
        bool removeSeed = saved is { Schema: 1, XianYuanShi: 10, WalletRevision: > 0 };
        if (removeSeed)
            saved = saved with { XianYuanShi = 0, WalletRevision = checked(saved.WalletRevision + 1) };
        lock (player.Service.WorkshopGate)
        {
            var account = player.Service.WorkshopAccount(Principal);
            account.Wallet = new StoneAmounts(saved.YuanShi, saved.XianYuanShi);
            account.Revision = saved.WalletRevision;
        }
        player.Workshop.Restore(Principal, growth, saved.Workshop);
        foreach (var grant in saved.Grants) gm.Receipts.Add(grant.Key, grant.Value);
        if (saved.Schema < SaveSchema)
            store.Commit(saved with { Schema = SaveSchema, Identity = Identity }, backupSchema: saved.Schema);
    }

    public (string Text, int Delay) Open()
    {
        // Only the server operator supplies this path. Never accept script text or a checkpoint from a client.
        var updated = LoadChapter();
        var progress = Chapter.CaptureProgress();
        updated.BindServerPlan(progress.ReadAptitude());
        updated.RestoreProgress(progress);
        Close();
        Chapter = updated;
        session = new MudPrototypeSession(Chapter, () => { }, () => { }, trainingRules: training, character: this);
        screen = new MudScreen(session);
        return ($"〔{Identity.Name} · UID：{Identity.Uid}〕\n" + screen.Render(null), screen.Delay);
    }

    public (string Text, int Delay) Submit(string command)
    {
        var before = (Chapter.Current, Chapter.FlowerSteps, session.InBattle);
        string text = screen.Render(command.Trim(), afterCommand: () =>
        {
            if (before == (Chapter.Current, Chapter.FlowerSteps, session.InBattle)) return;
            if (before.Current == MudChapter.Keepsakes) Award("mud-depart", MudChapter.DepartureStones);
            if (before.Current == MudChapter.Registration) Award("mud-register", MudChapter.RegistrationStones);
            if (Chapter.OpenedAperture && !Growth.Awakened)
            {
                var request = new CultivationRequest(CultivationCommand.Awaken, 1, "mud-ceremony", Growth.Revision);
                if (player.Cultivation.Handle(Principal, request).Result != CultivationResult.Ok)
                    throw new InvalidOperationException("Ceremony settlement failed.");
            }
            Save();
        });
        return (text, screen.Delay);
    }

    private void Award(string id, long amount)
    {
        if (player.Service.GrantReward(Principal, RewardSource.Activity, id, amount) != EconomyResult.Ok)
            throw new InvalidOperationException("Story reward settlement failed.");
    }

    public GmReply ExecuteGm(string command)
    {
        var before = State;
        var result = gm.Execute(command);
        var after = State;
        // Failed refinement may destroy an instance and charge a fee.
        if (before.Revision != after.Revision || before.EconomyRevision != after.EconomyRevision ||
            before.CultivationRevision != after.CultivationRevision)
        {
            Save();
            if (result.Ok && !result.Replayed && result.Data is LocalGmConsole.GrantDetails { Kind: "item" or "gu" } grant)
                session?.NotifyItem(grant.Name, grant.Quantity);
        }
        return result;
    }

    private void Save()
    {
        var state = State;
        store.Commit(new MudSave(SaveSchema, Principal.PlayerId, Principal.HomeRealmId,
            Chapter.CaptureProgress(session?.InBattle == true), Growth.Awakened, Growth.RulesVersion,
            state.Wallet.YuanShi, state.Wallet.XianYuanShi, state.EconomyRevision,
            player.Workshop.Export(Principal, Growth), gm.Receipts, Identity));
    }

    public void Close()
    {
        session?.Dispose();
        session = null;
        screen = null;
    }

    public void Dispose() => Close();
}
