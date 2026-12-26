using System;
using System.Collections.Generic;

namespace InsectSpace.Gameplay.Modules
{
    internal enum PromiseState { None, Pending, Kept, Broken }

    internal interface INpcRelationships
    {
        NpcRelationshipSnapshot Capture(string npcId);
    }

    internal sealed class NpcRelationshipSnapshot
    {
        private readonly Dictionary<string, PromiseState> promises;
        private readonly HashSet<string> knownFacts;

        public string NpcId { get; }
        public int Trust { get; }
        internal NpcRelationshipSnapshot(string npcId, int trust, Dictionary<string, PromiseState> promises,
            HashSet<string> facts)
        {
            NpcId = npcId;
            Trust = trust;
            this.promises = new Dictionary<string, PromiseState>(promises, StringComparer.Ordinal);
            knownFacts = new HashSet<string>(facts, StringComparer.Ordinal);
        }

        public bool Knows(string factId) => knownFacts.Contains(factId);
        public PromiseState PromiseStatus(string id) => promises.TryGetValue(id, out var state) ? state : PromiseState.None;
    }

    // Local story read model. It is intentionally not a player-save or server authority.
    internal sealed class NpcRelationshipStore : INpcRelationships
    {
        private sealed class Record
        {
            public int Trust;
            public readonly Dictionary<string, PromiseState> Promises = new Dictionary<string, PromiseState>(StringComparer.Ordinal);
            public readonly HashSet<string> Facts = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Events = new HashSet<string>(StringComparer.Ordinal);
        }

        private readonly Dictionary<string, Record> records = new Dictionary<string, Record>(StringComparer.Ordinal);
        public bool AllowTestReset { get; }

        public NpcRelationshipStore(bool allowLocalTestReset = false)
        {
            AllowTestReset = allowLocalTestReset;
        }

        public NpcRelationshipSnapshot Capture(string npcId)
        {
            ValidateId(npcId, nameof(npcId));
            if (!records.TryGetValue(npcId, out var record)) record = new Record();
            return new NpcRelationshipSnapshot(npcId, record.Trust, record.Promises, record.Facts);
        }

        internal MudNpcProgress[] Export()
        {
            var result = new List<MudNpcProgress>(records.Count);
            foreach (var pair in records)
            {
                var record = pair.Value;
                var promises = new List<MudPromiseProgress>(record.Promises.Count);
                foreach (var promise in record.Promises)
                    promises.Add(new MudPromiseProgress { promiseId = promise.Key, state = (int)promise.Value });
                promises.Sort((left, right) => StringComparer.Ordinal.Compare(left.promiseId, right.promiseId));
                var facts = new List<string>(record.Facts);
                facts.Sort(StringComparer.Ordinal);
                var events = new List<string>(record.Events);
                events.Sort(StringComparer.Ordinal);
                result.Add(new MudNpcProgress
                {
                    npcId = pair.Key,
                    trust = record.Trust,
                    promises = promises.ToArray(),
                    knownFacts = facts.ToArray(),
                    processedEvents = events.ToArray()
                });
            }
            result.Sort((left, right) => StringComparer.Ordinal.Compare(left.npcId, right.npcId));
            return result.ToArray();
        }

        internal void Import(IEnumerable<MudNpcProgress> values)
        {
            records.Clear();
            if (values == null) return;
            foreach (var value in values)
            {
                if (value == null) throw new InvalidOperationException("Invalid MUD relationship progress.");
                ValidateId(value.npcId, nameof(value.npcId));
                var record = new Record { Trust = value.trust };
                if (value.promises != null)
                    foreach (var promise in value.promises)
                    {
                        ValidateId(promise.promiseId, nameof(promise.promiseId));
                        record.Promises.Add(promise.promiseId, (PromiseState)promise.state);
                    }
                if (value.knownFacts != null)
                    foreach (var fact in value.knownFacts) { ValidateId(fact, nameof(fact)); record.Facts.Add(fact); }
                if (value.processedEvents != null)
                    foreach (var eventId in value.processedEvents) { ValidateId(eventId, nameof(eventId)); record.Events.Add(eventId); }
                records.Add(value.npcId, record);
            }
        }

        internal void ResetForLocalJourney() => records.Clear();

        public bool ApplyTrustDelta(string eventId, string npcId, int delta)
        {
            var record = ForEvent(eventId, npcId);
            if (!record.Events.Add(eventId)) return false;
            record.Trust = (int)Math.Max(-100L, Math.Min(100L, (long)record.Trust + delta));
            return true;
        }

        public bool RecordPromise(string eventId, string npcId, string promiseId)
        {
            ValidateId(promiseId, nameof(promiseId));
            var record = ForEvent(eventId, npcId);
            if (record.Promises.ContainsKey(promiseId) || !record.Events.Add(eventId)) return false;
            record.Promises.Add(promiseId, PromiseState.Pending);
            return true;
        }

        public bool ResolvePromise(string eventId, string npcId, string promiseId, bool kept)
        {
            ValidateId(promiseId, nameof(promiseId));
            var record = ForEvent(eventId, npcId);
            if (!record.Promises.TryGetValue(promiseId, out var state) || state != PromiseState.Pending ||
                !record.Events.Add(eventId)) return false;
            record.Promises[promiseId] = kept ? PromiseState.Kept : PromiseState.Broken;
            return true;
        }

        public bool LearnFact(string eventId, string npcId, string factId)
        {
            ValidateId(factId, nameof(factId));
            var record = ForEvent(eventId, npcId);
            return record.Events.Add(eventId) && record.Facts.Add(factId);
        }

        public void ResetForLocalTest()
        {
            if (!AllowTestReset)
                throw new InvalidOperationException("NPC relationship reset is only available in a local test session.");
            records.Clear();
        }

        private Record ForEvent(string eventId, string npcId)
        {
            ValidateId(eventId, nameof(eventId));
            ValidateId(npcId, nameof(npcId));
            if (!records.TryGetValue(npcId, out var record)) records.Add(npcId, record = new Record());
            return record;
        }

        private static void ValidateId(string value, string parameter)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Stable relationship IDs cannot be empty.", parameter);
        }
    }
}
