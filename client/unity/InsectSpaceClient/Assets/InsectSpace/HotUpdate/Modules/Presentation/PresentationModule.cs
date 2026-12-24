using System.Collections.Generic;
using InsectSpace.Client;
using InsectSpace.Foundation;
using UnityEngine;

namespace InsectSpace.Gameplay.Modules
{
    internal sealed class PresentationModule : ModuleBase
    {
        public override string Id => "presentation";
        public override IReadOnlyList<string> Dependencies => new[] { "world", "battle", "content" };
        private BackendLobbyPanel home;
        private MudPrototypeSession local;

        public override void Start(ServiceRegistry services)
        {
            var context = services.Get<BootContext>();
            if (context.Configuration.localSmokeMode)
                local = new MudPrototypeSession(services.Get<MudChapter>(),
                    context.Connections.BeginLocalEncounter, context.Connections.CompleteLocalBattle);
            home = new GameObject("InsectSpace MUD Home").AddComponent<BackendLobbyPanel>();
            Object.DontDestroyOnLoad(home.gameObject);
            home.Initialize(context, local);
        }

        public override void Stop()
        {
            if (home != null)
            {
                home.gameObject.SetActive(false);
                Object.Destroy(home.gameObject);
            }
            local?.Dispose();
            local = null;
            home = null;
        }
    }
}
