using InsectSpace.Economy;
using InsectSpace.GuWorkshop;
using InsectSpace.Server.Cultivation;
using InsectSpace.Server.GuPaths;
using InsectSpace.Server.GuWorkshop;

namespace InsectSpace.Server.Economy;

// The console and the loopback host use the same fixture. Constructing it opens no sockets.
public sealed class LocalPlayerServices
{
    public EconomyPrincipal Principal { get; } = new(1, "local-home", "local-world", 1);
    public EconomyService Service { get; }
    public CultivationService Cultivation { get; }
    public GuPathService GuPaths { get; }
    public WorkshopService Workshop { get; }

    public LocalPlayerServices(bool workshopMode, IWorkshopClock clock = null, IWorkshopRandom random = null,
        WorkshopCatalog catalog = null, bool storyMode = false)
    {
        Service = new EconomyService(new InMemoryEconomyStore(), new[]
        {
            new WorldActionPrice("local-world-skill", new StoneAmounts(3, 0)),
            new WorldActionPrice("local-world-premium", new StoneAmounts(0, 1))
        });
        Service.CreateAccount(Principal, 100, 100);
        // Persistent MUD wallets start empty or are restored by MudPlayer.
        if (!storyMode)
        {
            Service.GrantReward(Principal, RewardSource.Activity, "local-activity-fixture", 100);
            Service.ApplyVerifiedRecharge(Principal, "local-simulated-paid-order", 10);
        }
        Cultivation = new CultivationService(new InMemoryCultivationStore(), new ServerAptitudeRandom());
        Cultivation.CreateCharacter(Principal);
        GuPaths = new GuPathService(GuPathService.LoadLocalCatalog());
        GuPaths.CreateCharacter(Principal);
        if (workshopMode)
        {
            Workshop = new WorkshopService(Service, catalog ?? WorkshopService.LoadLocalCatalog(), clock, random);
            Workshop.CreateCharacter(Principal);
        }
        else
        {
            foreach (var gu in GuPaths.Catalog.Entries)
                GuPaths.GrantOwned(Principal, "local-gu-fixture-" + gu.Id, gu.Id);
        }
    }
}
