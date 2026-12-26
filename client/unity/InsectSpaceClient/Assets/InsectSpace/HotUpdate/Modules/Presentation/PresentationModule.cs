using System;
using System.IO;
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
        private BootContext context;
        private MudChapter loading;
        private Simulation.MoonlightBattleRules training;
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
        private MudTerminal terminal;
        private Mud.MudServerLink server;
#endif

        public override void Start(ServiceRegistry services)
        {
            context = services.Get<BootContext>();
            if (context.Configuration.localSmokeMode)
            {
                training = Balance.TrainingRules.From(services.Get<Config.Tables>());
                loading = services.Get<MudChapter>();
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
                var args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-insectspace-mud-cultivation");
                if (NativeValidationProbe.LocalMudPort != 0 &&
                    (index >= 0) == (Array.IndexOf(args, "-insectspace-mud-offline") >= 0))
                    throw new InvalidOperationException("Choose one MUD mode using the current launcher.");
                if (index >= 0)
                {
                    if (NativeValidationProbe.LocalMudPort == 0 || index + 1 >= args.Length ||
                        !int.TryParse(args[index + 1], out int port))
                        throw new InvalidOperationException("Invalid LOCAL MUD cultivation endpoint.");
                    server = new Mud.MudServerLink(
                        Framework.GameFrameworkEntry.GetModule<Framework.Network.INetworkManager>(), port);
                }
#endif
            }
            else OpenHome();
        }

        public override void Tick(float elapsedSeconds)
        {
            if (loading != null && loading.Ready)
            {
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
                if (server != null)
                {
                    loading = null;
                    OpenHome();
                    return;
                }
#endif
                string savePath = Environment.GetEnvironmentVariable("INSECTSPACE_MUD_SAVE_PATH");
                if (string.IsNullOrWhiteSpace(savePath))
                    savePath = Path.Combine(Application.persistentDataPath, "LocalMud", "progress.json");
                local = new MudPrototypeSession(loading,
                    context.Connections.BeginLocalEncounter, context.Connections.CompleteLocalBattle,
                    new LocalMudProgressRepository(savePath), training);
                loading = null;
                OpenHome();
            }
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
            terminal?.Poll(elapsedSeconds);
#endif
        }

        private void OpenHome()
        {
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
            if ((local != null || server != null) && NativeValidationProbe.LocalMudPort != 0)
            {
                Application.targetFrameRate = 15;
                foreach (var camera in Camera.allCameras) camera.enabled = false;
                terminal = new MudTerminal(local, context.Resources.ActiveVersion, NativeValidationProbe.LocalMudPort, server);
                return;
            }
#endif
            home = new GameObject("InsectSpace MUD Home").AddComponent<BackendLobbyPanel>();
            UnityEngine.Object.DontDestroyOnLoad(home.gameObject);
            home.Initialize(context, local);
        }

        public override void Stop()
        {
#if DEVELOPMENT_BUILD && ENABLE_IL2CPP && !UNITY_EDITOR && UNITY_STANDALONE_WIN
            server?.Dispose();
            server = null;
            terminal?.Dispose();
            terminal = null;
#endif
            if (home != null)
            {
                home.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(home.gameObject);
            }
            local?.Dispose();
            local = null;
            home = null;
            loading = null;
            training = null;
            context = null;
        }
    }
}
