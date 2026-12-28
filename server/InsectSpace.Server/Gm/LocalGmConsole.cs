using System.Globalization;
using InsectSpace.Cultivation;
using InsectSpace.Economy;
using InsectSpace.GuWorkshop;
using InsectSpace.Server.Economy;
using InsectSpace.Server.GuWorkshop;
using InsectSpace.Server.Mud;
using InsectSpace.Gameplay.Modules;

namespace InsectSpace.Server.Gm;

public sealed record GmReply(bool Ok, string Code, string Message, object Data = null, bool Replayed = false);

// Only the local server process owns this input. Never route player packets to Execute.
public sealed class LocalGmConsole
{
    private const string Help = """
        〔本机 GM · 玩家 1〕  输入中英文、编号或快捷指令
          [1] /s 状态 status    [2] /b 背包 bag    [3] /c 目录 catalog
              /w 元石 stones        /i 道具 items      /g 蛊虫 gu
          筛选目录：/c 月光 或 catalog gu

        〔发放〕  名称或定义 ID，数量默认 1
          /gi 30001 10    发道具 月兰花瓣 10    give item 30001 10
          /gg 1001 2      发蛊 月光蛊 2         give gu 1001 2
          /gs 50          发元石 50             give stones 50
          操作号防重复：give gu 1002 1 @test-01

        〔养炼〕  使用背包中的实例号，遵循工作坊消耗及成功率
          开窍 awaken    喂养 feed 1    炼化 refine 1    装备 equip 1 2
          卸下 unequip   炼化失败可能损毁蛊虫
          /h 帮助 help 或 ?    /q 退出 quit 或 exit
        """;

    private sealed record Definition(string Kind, int Id, string Name, int Rank = 0);
    internal sealed record Grant(string Kind, int Id, int Quantity);
    internal sealed record GrantDetails(long PlayerId, string Kind, int DefinitionId, string Name,
        int Quantity, long Total, long[] InstanceIds, string Key);
    internal sealed record GrantReceipt(Grant Grant, GmReply Reply);
    internal Dictionary<string, GrantReceipt> Receipts { get; } = new(StringComparer.Ordinal);
    internal MudPlayer Story { get; init; }
    private readonly LocalPlayerServices player;
    private readonly Definition[] definitions;
    private EconomyPrincipal Principal => player.Principal;
    private WorkshopService Workshop => player.Workshop;
    private WorkshopSnapshot Snapshot() => Workshop.Snapshot(Principal, player.Cultivation.Snapshot(Principal));

    public LocalGmConsole(LocalPlayerServices player)
    {
        this.player = player ?? throw new ArgumentNullException(nameof(player));
        if (Workshop == null) throw new ArgumentException("LOCAL GM requires the workshop fixture.");
        var catalog = Workshop.Catalog;
        definitions = catalog.Items.Values.OrderBy(x => x.Id).Select(x => new Definition("item", x.Id, x.Name))
            .Concat(catalog.Care.Keys.Order().Select(catalog.Gu.Get)
                .Select(x => new Definition("gu", x.Id, x.Name, x.Rank))).ToArray();
    }

    public GmReply Execute(string input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 256 || input.Any(c => char.IsControl(c) && c != '\t'))
            return Error("InvalidInput", "请输入 1 至 256 个字符的单行指令。");
        string[] words = input.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        string verb = words[0].ToLowerInvariant();
        if (verb[0] == '／') verb = "/" + verb[1..];
        if (words.Length == 1)
        {
            switch (verb)
            {
                case "/h" or "/?" or "help" or "帮助" or "?" or "？": return new(true, "Help", Help);
                case "/s" or "1" or "status" or "look" or "状态" or "角色": return Status();
                case "/b" or "2" or "bag" or "inventory" or "背包" or "行囊": return Bag(true, true);
                case "/i" or "items" or "道具": return Bag(true, false);
                case "/g" or "gu" or "蛊虫": return Bag(false, true);
                case "/w" or "stones" or "wallet" or "元石" or "钱包": return Status();
                case "awaken" or "开窍": return Awaken();
                case "/q" or "quit" or "exit" or "stop" or "退出" or "停服": return new(true, "Quit", "本机 GM 已退出。");
            }
        }
        return verb switch
        {
            "/c" or "3" or "目录" or "catalog" or "list" when words.Length <= 2 => Catalog(words.ElementAtOrDefault(1)),
            "发" or "发放" or "give" or "grant" => Give(words[1..]),
            "/gi" or "发道具" or "发物品" => Give(["item", .. words[1..]]),
            "/gg" or "发蛊" or "发蛊虫" => Give(["gu", .. words[1..]]),
            "/gs" or "发元石" => Give(["stones", .. words[1..]]),
            "喂养" or "feed" => Use(WorkshopCommand.Feed, words[1..]),
            "炼化" or "refine" => Use(WorkshopCommand.Refine, words[1..]),
            "装备" or "equip" when words.Length > 1 => Use(WorkshopCommand.Equip, words[1..]),
            "卸下" or "unequip" when words.Length == 1 => Use(WorkshopCommand.Equip, []),
            _ => Error("UnknownCommand", "指令或参数不正确。输入 /h 查看示例。")
        };
    }

    private string WalletLabel(WorkshopSnapshot state) =>
        $"元石 {state.Wallet.YuanShi}" + (Story == null ? $"    仙元石 {state.Wallet.XianYuanShi}（模拟）" : "");

    private GmReply Status()
    {
        var state = Snapshot();
        var growth = player.Cultivation.Snapshot(Principal);
        string rank = Story?.RankLabel ?? (growth.Awakened ? $"{growth.Rank} 转 · 元海 {growth.Aptitude.SeaPercent}%" : "未开窍");
        string[] storyItems = Story?.Chapter.BagItems ?? [];
        int materialTypes = state.Materials.Count + storyItems.Length;
        string position = growth.Awakened ? $"  止步 {growth.Aptitude.StopStep}" :
            Story?.Chapter.Current == MudChapter.Flow ? $"  花海已走 {Story.Chapter.FlowerSteps} 步" : "";
        bool battleActive = state.BattleActive || Story?.InTrial == true;
        string connection = Story == null ? "" : Story.ClientConnected ? "  ·  客户端在线" : "  ·  客户端离线";
        return new(true, "Status",
            $"〔玩家 {state.PlayerId} · {rank}〕  {(battleActive ? "战斗中" : "空闲")}{connection}\n" +
            $"{WalletLabel(state)}    " +
            $"道具 {materialTypes} 种    蛊虫 {state.Inventory.Count}/{WorkshopSnapshot.MaxInstances}" +
            (Story == null ? "" : $"\n{Story.Identity.Name}  UID：{Story.Identity.Uid} · {Story.Chapter.Scene.Name}  {Story.Chapter.Current}{position}"),
            new { state.PlayerId, state.HomeRealmId, state.Rank, growth.Aptitude.SeaPercent, battleActive,
                displayName = Story?.Identity.Name, uid = Story?.Identity.Uid,
                grade = CultivationRules.GradeName(growth.Aptitude.Grade), growth.Aptitude.StopStep,
                growth.Awakened, clientConnected = Story?.ClientConnected,
                sceneId = Story?.Chapter.Current, flowerSteps = Story?.Chapter.FlowerSteps,
                relationships = Story?.Chapter.CaptureProgress().relationships.Select(n => new
                {
                    n.npcId, n.trust, n.knownFacts, promises = n.promises.Select(p => new { p.promiseId, p.state })
                }),
                state.Wallet.YuanShi, state.Wallet.XianYuanShi, materialTypes,
                guCount = state.Inventory.Count, state.Revision, state.EconomyRevision });
    }

    private GmReply Catalog(string filter)
    {
        var rows = definitions.Where(x => filter == null || x.Kind.Equals(filter, StringComparison.OrdinalIgnoreCase)
            || filter == (x.Kind == "item" ? "道具" : "蛊虫") || x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || x.Id.ToString() == filter).ToArray();
        string text = string.Join("\n", rows.Select(x => $"  {x.Id}  {x.Name}  ·  " +
            (x.Kind == "item" ? "道具" : $"{x.Rank} 转蛊虫")));
        return new(true, "Catalog", "〔可发放目录 · 定义 ID〕\n" + (rows.Length == 0 ? "没有匹配项。" : text), rows);
    }

    private GmReply Bag(bool showItems, bool showGu)
    {
        var state = Snapshot();
        var storyItems = showItems ? Story?.Chapter.BagItems ?? [] : [];
        var items = state.Materials.Where(_ => showItems).Select(x => new { x.Id, Workshop.Catalog.Items[x.Id].Name, x.Count }).ToArray();
        var gu = state.Inventory.Where(_ => showGu).Select(x => new
        {
            instanceId = x.Id, x.DefinitionId, Workshop.Catalog.Gu.Get(x.DefinitionId).Name, x.Refined,
            fedSeconds = Math.Max(0, x.FedUntil - state.ServerSeconds), equipped = state.Loadout.Contains(x.Id)
        }).ToArray();
        var lines = new List<string> { $"〔背包 · 玩家 {state.PlayerId}〕  {WalletLabel(state)}" };
        if (showItems)
        {
            lines.Add(items.Length + storyItems.Length == 0 ? "道具  暂无" : "道具");
            if (storyItems.Length > 0) lines.Add("  随身  " + string.Join("、", storyItems));
            lines.AddRange(items.Select(x => $"  {x.Id}  {x.Name} ×{x.Count}"));
        }
        if (showGu)
        {
            lines.Add(gu.Length == 0 ? "蛊虫  暂无" : "蛊虫 · 实例号");
            lines.AddRange(gu.Select(x => $"  #{x.instanceId}  {x.Name}  ·  {(x.Refined ? "已炼化" : "未炼化")}  ·  " +
                (x.fedSeconds == 0 ? "休眠" : $"饱食 {x.fedSeconds} 秒") + (x.equipped ? "  ·  已装备" : "")));
        }
        if (showGu && Story?.Chapter.HasPracticeGu == true) lines.Add("  试招借用：月光蛊（不计入持有）");
        return new(true, "Bag", string.Join("\n", lines), new
        {
            state.PlayerId, state.Revision, state.Wallet.YuanShi, state.Wallet.XianYuanShi, storyItems, items, gu
        });
    }

    private GmReply Give(string[] args)
    {
        string key = null;
        if (args.Length > 0 && args[^1].StartsWith('@'))
        {
            key = args[^1][1..];
            if (!EconomyPacketCodec.ValidId(key)) return Error("InvalidKey", "操作号无效，示例：@test-01。");
            args = args[..^1];
        }
        string kind = args.FirstOrDefault()?.ToLowerInvariant() switch
        {
            "item" or "道具" or "物品" => "item",
            "gu" or "蛊" or "蛊虫" => "gu",
            "stones" or "yuanshi" or "元石" => "stones",
            _ => null
        };
        if (kind != null) args = args[1..];
        if (args.Length is < 1 or > 2 || kind == "stones" && args.Length != 1)
            return Error("Usage", "用法：发道具 月华石 3 / 发蛊 月光蛊 1 / 发元石 50");
        int count = 1;
        if ((kind == "stones" || args.Length == 2) &&
            (!int.TryParse(args[^1], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1))
            return Error("InvalidQuantity", "数量必须是正整数。");
        Definition entry;
        if (kind == "stones") entry = new("stones", 0, "元石");
        else
        {
            var matches = definitions.Where(x => (kind == null || kind == x.Kind) &&
                (x.Id.ToString() == args[0] || x.Name.Equals(args[0], StringComparison.OrdinalIgnoreCase))).ToArray();
            if (matches.Length != 1) return Error("UnknownDefinition", "没有唯一匹配的定义，请输入 目录 / catalog 核对类型和 ID。");
            entry = matches[0];
        }
        var grant = new Grant(entry.Kind, entry.Id, count);
        if (key != null && Receipts.TryGetValue(key, out var past))
            return past.Grant == grant ? past.Reply with { Replayed = true, Message = "已处理，未重复发放。 " + past.Reply.Message }
                : Error("IdempotencyConflict", "此操作号已用于另一笔发放。");
        if (key != null && Receipts.Count >= WorkshopService.MaxOperations)
            return Error("CapacityExceeded", "本次会话的操作号已满。");
        if (player.Service.Snapshot(Principal).Phase == ReservePhase.InBattle)
            return Error("BattleActive", "战斗中不能发放，请先结束战斗。");

        long[] instanceIds = [];
        if (entry.Kind == "stones")
        {
            var result = player.Service.GrantReward(Principal, RewardSource.Activity, "local-gm-" + Guid.NewGuid().ToString("N"), count);
            if (result != EconomyResult.Ok) return Error(result.ToString(), "发放元石失败。");
        }
        else
        {
            var result = Workshop.GrantLocal(Principal, entry.Kind == "gu", entry.Id, count, out instanceIds);
            if (result != WorkshopResult.Ok) return WorkshopError(result);
        }
        var state = Snapshot();
        long total = entry.Kind switch
        {
            "stones" => state.Wallet.YuanShi,
            "item" => state.Materials.Single(x => x.Id == entry.Id).Count,
            _ => state.Inventory.Count(x => x.DefinitionId == entry.Id)
        };
        string ids = instanceIds.Length == 0 ? "" : "  ·  实例 #" + string.Join(", #", instanceIds);
        var reply = new GmReply(true, "Granted", $"玩家 {state.PlayerId}  ·  {entry.Name} +{count}  ·  共 {total}{ids}",
            new GrantDetails(state.PlayerId, entry.Kind, entry.Id, entry.Name, count, total, instanceIds, key));
        if (key != null) Receipts.Add(key, new(grant, reply));
        return reply;
    }

    private GmReply Awaken()
    {
        var growth = player.Cultivation.Snapshot(Principal);
        var response = player.Cultivation.Handle(Principal,
            new CultivationRequest(CultivationCommand.Awaken, 1, Guid.NewGuid().ToString("N"), growth.Revision),
            player.Service.Snapshot(Principal).Phase == ReservePhase.InBattle);
        return response.Result == CultivationResult.Ok ? Status() :
            Error(response.Result.ToString(), response.Result == CultivationResult.AlreadyAwakened ? "角色已开窍。" : "当前无法开窍。");
    }

    private GmReply Use(WorkshopCommand action, string[] args)
    {
        if (action != WorkshopCommand.Equip && args.Length != 1)
            return Error("Usage", "需要背包中的实例号。例如：炼化 1 / equip 1 2。");
        var ids = new long[args.Length];
        for (int i = 0; i < args.Length; i++)
        {
            string value = args[i].StartsWith('#') ? args[i][1..] : args[i];
            if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ids[i]) || ids[i] <= 0)
                return Error("InvalidInstance", "请输入正整数实例号。");
        }
        var growth = player.Cultivation.Snapshot(Principal);
        var state = Workshop.Snapshot(Principal, growth);
        int food = 0;
        if (action == WorkshopCommand.Feed)
        {
            var gu = state.Inventory.FirstOrDefault(x => x.Id == ids[0]);
            if (gu == null) return WorkshopError(WorkshopResult.NotOwned);
            food = Workshop.Catalog.Care[gu.DefinitionId].Food;
        }
        var request = new WorkshopRequest(action, 1, Guid.NewGuid().ToString("N"), state.Revision, state.EconomyRevision,
            state.CatalogHash, food, ids);
        var result = Workshop.Handle(Principal, request, growth).Result;
        return result == WorkshopResult.Ok ? Bag(true, true) : WorkshopError(result);
    }

    private static GmReply WorkshopError(WorkshopResult result) => Error(result.ToString(), result switch
    {
        WorkshopResult.CapacityExceeded => "背包容量不足：每种道具最多 9999 件，蛊虫最多 64 只。",
        WorkshopResult.BattleActive => "战斗中不能修改背包。",
        WorkshopResult.NotOwned => "背包中没有该实例，请用 gu 查看实例号。",
        WorkshopResult.RankRequired => "尚未开窍或转数不足。",
        WorkshopResult.FailedDestroyed => "炼化失败，蛊虫已损毁，费用已扣除。",
        WorkshopResult.FailedPreserved => "炼化失败，蛊虫保留，费用已扣除。",
        _ => "工作坊操作未成功，请检查背包和角色状态。"
    });

    private static GmReply Error(string code, string message) => new(false, code, message);
}
