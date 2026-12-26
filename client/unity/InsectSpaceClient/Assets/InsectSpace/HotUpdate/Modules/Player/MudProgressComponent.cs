using System;
using System.Collections.Generic;
using InsectSpace.Cultivation;

namespace InsectSpace.Gameplay.Modules
{
    [Serializable]
    public sealed class MudProgressComponent
    {
        public const int CurrentSchemaVersion = 1;

        public int schemaVersion = CurrentSchemaVersion;
        public string sceneId;
        public string keepsake;
        public string answer;
        public bool openedAperture;
        public AptitudeGrade aptitudeGrade;
        public int seaPercent;
        public int stopStep;
        public int flowerSteps;
        public bool accompanied;
        public bool interruptedTrial;
        public MudNpcProgress[] relationships = Array.Empty<MudNpcProgress>();

        internal Aptitude ReadAptitude()
        {
            // Existing v1 saves predate the LOCAL ceremony result.
            if (aptitudeGrade == AptitudeGrade.None && seaPercent == 0 && stopStep == 0) return null;
            if (aptitudeGrade < AptitudeGrade.Ding || aptitudeGrade > AptitudeGrade.Jia)
                throw new InvalidOperationException("Invalid MUD aptitude grade.");
            return new Aptitude(aptitudeGrade, seaPercent, stopStep);
        }

        public void Validate()
        {
            if (schemaVersion != CurrentSchemaVersion)
                throw new InvalidOperationException("Unsupported MUD progress schema.");
            ValidateId(sceneId, nameof(sceneId));
            ReadAptitude();
            if (flowerSteps < 0 || (flowerSteps > 0 && flowerSteps >= stopStep))
                throw new InvalidOperationException("Invalid MUD walking progress.");
            if (keepsake == null || keepsake.Length > 64 || (answer != null && answer.Length > 64))
                throw new InvalidOperationException("Invalid MUD progress text.");
            if (relationships == null || relationships.Length > 128)
                throw new InvalidOperationException("Invalid MUD relationship count.");

            var npcIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var npc in relationships)
            {
                if (npc == null) throw new InvalidOperationException("Invalid MUD relationship record.");
                ValidateId(npc.npcId, nameof(npc.npcId));
                if (!npcIds.Add(npc.npcId) || npc.trust < -100 || npc.trust > 100 ||
                    npc.promises == null || npc.promises.Length > 256 ||
                    npc.knownFacts == null || npc.knownFacts.Length > 2048 ||
                    npc.processedEvents == null || npc.processedEvents.Length > 4096)
                    throw new InvalidOperationException("Invalid MUD relationship data.");

                var promiseIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var promise in npc.promises)
                {
                    if (promise == null) throw new InvalidOperationException("Invalid MUD promise record.");
                    ValidateId(promise.promiseId, nameof(promise.promiseId));
                    if (!promiseIds.Add(promise.promiseId) ||
                        promise.state < (int)PromiseState.Pending || promise.state > (int)PromiseState.Broken)
                        throw new InvalidOperationException("Invalid MUD promise state.");
                }
                ValidateUniqueIds(npc.knownFacts, "known fact");
                ValidateUniqueIds(npc.processedEvents, "processed event");
            }
        }

        private static void ValidateUniqueIds(string[] values, string label)
        {
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string value in values)
            {
                ValidateId(value, label);
                if (!unique.Add(value)) throw new InvalidOperationException("Duplicate MUD " + label + ".");
            }
        }

        private static void ValidateId(string value, string label)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 128 ||
                value.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new InvalidOperationException("Invalid MUD " + label + ".");
        }
    }

    [Serializable]
    public sealed class MudNpcProgress
    {
        public string npcId;
        public int trust;
        public MudPromiseProgress[] promises = Array.Empty<MudPromiseProgress>();
        public string[] knownFacts = Array.Empty<string>();
        public string[] processedEvents = Array.Empty<string>();
    }

    [Serializable]
    public sealed class MudPromiseProgress
    {
        public string promiseId;
        public int state;
    }

    internal interface IMudProgressRepository
    {
        bool Exists { get; }
        MudProgressComponent Load();
        void Save(MudProgressComponent progress);
        void Delete();
    }
}
