using System;
using System.Collections.Generic;

namespace InsectSpace.Gameplay.Modules
{
    internal enum MudStage { Home, Departed, Awakened, Registered, Practice }

    // Plain DTOs shared by the Core JSON reader and the headless content tests.
    [Serializable]
    internal sealed class MudBeat
    {
        public string Text = null;
        public int DelayMs = 0;
        public string[] ByGrade = null;
        public string[] ByPressure = null;
    }

    [Serializable]
    internal sealed class MudChoice
    {
        public string Command = null;
        public string Text = null;
        public MudBeat[] Reply = null;
        public string Next = null;
        public string Otherwise = null;
    }

    [Serializable]
    internal sealed class MudScene
    {
        public string Id = null;
        public string Name = null;
        public MudBeat[] Lines = null;
        public string Next = null;
        public bool FreeReply = false;
        public MudBeat[] FreeResponse = null;
        public MudChoice[] Choices = null;
        [NonSerialized] public string[] Options;
        [NonSerialized] public MudStage Stage;
        public bool Automatic => !string.IsNullOrEmpty(Next);
    }

    [Serializable]
    internal sealed class MudScript
    {
        public const string Address = "mud_chapter_01";
        public int Version = 0;
        public string[] Presets = null;
        public MudScene[] Scenes = null;

        private static void ValidateBeats(MudScene scene, MudBeat[] beats)
        {
            if (beats == null) return;
            bool revealed = scene.Stage >= MudStage.Awakened;
            bool InvalidText(string text)
            {
                if (string.IsNullOrWhiteSpace(text)) return true;
                text = text.Replace("{name}", "").Replace("{first}", "").Replace("{last}", "");
                if (revealed) text = text.Replace("{grade}", "").Replace("{sea}", "");
                if (scene.Id == MudChapter.Flow) text = text.Replace("{walked}", "");
                if (scene.Id == MudChapter.Awaken || revealed) text = text.Replace("{steps}", "");
                return text.Contains("{") || text.Contains("}");
            }
            foreach (var line in beats)
            {
                bool pressure = line?.ByPressure?.Length > 0;
                bool grade = line?.ByGrade?.Length > 0;
                var variants = pressure ? line.ByPressure : line?.ByGrade;
                if (line == null || line.DelayMs < 0 || line.DelayMs > 9000 ||
                    (pressure && (scene.Id != MudChapter.Flow || grade)) || (grade && !revealed) ||
                    (pressure || grade
                        ? !string.IsNullOrEmpty(line.Text) || variants.Length != 4 || Array.Exists(variants, InvalidText)
                        : InvalidText(line.Text)))
                    throw new InvalidOperationException("Invalid MUD paragraph: " + scene.Id);
            }
        }

        public Dictionary<string, MudScene> Validate()
        {
            if (Version != 1 || Scenes == null || Presets == null || Presets.Length == 0)
                throw new InvalidOperationException("Invalid MUD chapter header.");
            var nodes = new Dictionary<string, MudScene>(StringComparer.Ordinal);
            foreach (var scene in Scenes)
            {
                if (scene == null || string.IsNullOrWhiteSpace(scene.Id) || string.IsNullOrWhiteSpace(scene.Name) ||
                    scene.Id.Length > 128 || nodes.ContainsKey(scene.Id) || scene.Lines == null || scene.Lines.Length == 0)
                    throw new InvalidOperationException("Invalid or duplicate MUD scene: " + scene?.Id);
                nodes.Add(scene.Id, scene);
            }

            void Require(string id)
            {
                if (string.IsNullOrWhiteSpace(id) || !nodes.ContainsKey(id))
                    throw new InvalidOperationException("Unknown MUD destination: " + id);
            }
            Require(MudChapter.Start);
            Require(MudChapter.Awaken);
            Require(MudChapter.Sea);
            if (nodes[MudChapter.Awaken].Automatic || !nodes[MudChapter.Sea].Automatic ||
                new HashSet<string>(Presets).Count != Presets.Length)
                throw new InvalidOperationException("Invalid MUD ceremony or duplicate preset.");
            foreach (var id in Presets) Require(id);
            foreach (var scene in Scenes)
            {
                int count = scene.Choices?.Length ?? 0;
                if ((scene.Automatic ? count != 0 || scene.FreeReply : count < 1 || count > 5) ||
                    (!scene.FreeReply && scene.FreeResponse?.Length > 0))
                    throw new InvalidOperationException("Invalid MUD choices: " + scene.Id);
                scene.Options = new string[count];
                var commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < count; i++)
                {
                    var choice = scene.Choices[i];
                    if (choice == null || string.IsNullOrWhiteSpace(choice.Text) || string.IsNullOrWhiteSpace(choice.Command) ||
                        choice.Text.Length > 64 || choice.Command.Length > 64 ||
                        !commands.Add(choice.Command) || !commands.Add(choice.Text))
                        throw new InvalidOperationException("Invalid or ambiguous MUD choice: " + scene.Id);
                    scene.Options[i] = choice.Text;
                    Require(choice.Next);
                    bool walking = scene.Id == MudChapter.Bank || scene.Id == MudChapter.Flow;
                    if (walking && (choice.Next != MudChapter.Awaken || choice.Otherwise != MudChapter.Flow))
                        throw new InvalidOperationException("Invalid MUD movement destination: " + scene.Id);
                    bool conditional = walking || scene.Id == MudChapter.Registration || scene.Id == MudChapter.Review ||
                        (scene.Id == MudChapter.Crossing && choice.Command == "ford") ||
                        (scene.Id == MudChapter.Wait && choice.Command == "wait");
                    if (conditional) Require(choice.Otherwise);
                    else if (!string.IsNullOrEmpty(choice.Otherwise))
                        throw new InvalidOperationException("Unexpected MUD alternative: " + scene.Id);
                    if (scene.FreeReply && (choice.Next != scene.Choices[0].Next || choice.Otherwise != scene.Choices[0].Otherwise))
                        throw new InvalidOperationException("Ambiguous MUD free reply: " + scene.Id);
                }
                // Interactive loops (e.g. practice) are valid. An automatic loop would hang skip.
                var cursor = scene;
                for (int steps = 0; cursor.Automatic; steps++)
                {
                    if (steps >= nodes.Count) throw new InvalidOperationException("MUD narration cycle: " + scene.Id);
                    Require(cursor.Next);
                    cursor = nodes[cursor.Next];
                }
            }
            void RequireCommands(string id, params string[] expected)
            {
                Require(id);
                var scene = nodes[id];
                if (scene.Options.Length != expected.Length ||
                    Array.Exists(expected, key => !Array.Exists(scene.Choices, choice => choice.Command == key)))
                    throw new InvalidOperationException("Invalid MUD gameplay commands: " + id);
            }
            RequireCommands(MudChapter.Offer, "promise", "decline");
            RequireCommands(MudChapter.Cave, "catch", "steady");
            RequireCommands(MudChapter.Crossing, "ford", "wade");
            RequireCommands(MudChapter.Bank, "step", "press");
            RequireCommands(MudChapter.Flow, "step", "press");
            RequireCommands(MudChapter.Registration, "help elder", "register");
            RequireCommands(MudChapter.Wait, "wait", "leave");
            RequireCommands(MudChapter.NoPromise, "greet", "alone");
            RequireCommands(MudChapter.Trusted, "shortcut", "road");
            RequireCommands(MudChapter.Training, "train");
            AssignStages(nodes);
            return nodes;
        }

        // Inserted narration inherits its incoming state. A save ID must never imply two inventories.
        private static void AssignStages(Dictionary<string, MudScene> nodes)
        {
            var visited = new HashSet<string>();
            var frontier = new Stack<MudScene>();
            void Visit(string id, MudStage stage)
            {
                var node = nodes[id];
                if (id == MudChapter.Training && stage == MudStage.Registered) stage = MudStage.Practice;
                if (visited.Add(id))
                {
                    node.Stage = stage;
                    frontier.Push(node);
                }
                else if (node.Stage != stage) throw new InvalidOperationException("Conflicting MUD progress: " + id);
            }
            Visit(MudChapter.Start, MudStage.Home);
            while (frontier.Count > 0)
            {
                var scene = frontier.Pop();
                ValidateBeats(scene, scene.Lines);
                ValidateBeats(scene, scene.FreeResponse);
                var next = scene.Stage;
                switch (scene.Id)
                {
                    case MudChapter.Keepsakes: next = MudStage.Departed; break;
                    case MudChapter.Sea: next = MudStage.Awakened; break;
                    case MudChapter.Registration: next = MudStage.Registered; break;
                }
                if (scene.Automatic) Visit(scene.Next, next);
                else foreach (var choice in scene.Choices)
                {
                    ValidateBeats(scene, choice.Reply);
                    Visit(choice.Next, next);
                    if (!string.IsNullOrEmpty(choice.Otherwise)) Visit(choice.Otherwise, next);
                }
            }
            foreach (var id in nodes.Keys)
                if (!visited.Contains(id)) throw new InvalidOperationException("Unreachable MUD scene: " + id);
            if (!nodes.TryGetValue(MudChapter.Keepsakes, out var items) || items.Stage != MudStage.Home || items.Automatic ||
                nodes[MudChapter.Awaken].Stage != MudStage.Departed || nodes[MudChapter.Sea].Stage != MudStage.Departed ||
                nodes[MudChapter.Registration].Stage != MudStage.Awakened ||
                nodes[MudChapter.Training].Stage != MudStage.Practice)
                throw new InvalidOperationException("Invalid MUD milestone order.");
        }
    }
}
