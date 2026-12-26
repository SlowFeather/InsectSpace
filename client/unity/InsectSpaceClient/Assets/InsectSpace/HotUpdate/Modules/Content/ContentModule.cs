using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using InsectSpace.Client;
using InsectSpace.Foundation;
using UnityEngine;
using YooAsset;

namespace InsectSpace.Gameplay.Modules
{
    // Scene/story/quest/reward presentation is data-driven. Rewards remain server-owned.
    internal sealed class ContentModule : ModuleBase
    {
        public override string Id => "content";
        public override IReadOnlyList<string> Dependencies => new[] { "world", "config" };
        private IEnumerator read;

        public override void Start(ServiceRegistry services)
        {
            var context = services.Get<BootContext>();
            if (!context.Configuration.localSmokeMode) return;
            var chapter = services.Get<MudChapter>();
            read = context.Resources.ReadBytes(MudScript.Address, bytes =>
                chapter.Initialize(JsonUtility.FromJson<MudScript>(Encoding.UTF8.GetString(bytes))));
            read.MoveNext();
        }

        public override void Tick(float elapsedSeconds)
        {
            // Finish ReadBytes on the module thread so load/validation errors reach bootstrap.
            if (read == null || (read.Current is AssetHandle handle && !handle.IsDone)) return;
            if (!read.MoveNext()) read = null;
        }

        public override void Stop()
        {
            (read as IDisposable)?.Dispose();
            read = null;
        }
    }
}
