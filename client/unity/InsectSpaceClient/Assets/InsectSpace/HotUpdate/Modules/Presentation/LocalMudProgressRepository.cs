using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace InsectSpace.Gameplay.Modules
{
    internal sealed class LocalMudProgressRepository : IMudProgressRepository
    {
        private const int MaxFileBytes = 262144;
        private readonly string path;

        public LocalMudProgressRepository(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException(nameof(path));
            this.path = path;
        }

        public bool Exists => File.Exists(path);

        public MudProgressComponent Load()
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            if (info.Length <= 0 || info.Length > MaxFileBytes)
                throw new InvalidDataException("MUD save size is invalid.");
            var progress = JsonUtility.FromJson<MudProgressComponent>(File.ReadAllText(path, Encoding.UTF8));
            if (progress == null) throw new InvalidDataException("MUD save is empty or invalid.");
            progress.Validate();
            return progress;
        }

        public void Save(MudProgressComponent progress)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            progress.Validate();
            var contents = JsonUtility.ToJson(progress, true);
            if (Encoding.UTF8.GetByteCount(contents) > MaxFileBytes)
                throw new InvalidDataException("MUD save is too large.");

            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, contents, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public void Delete()
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
