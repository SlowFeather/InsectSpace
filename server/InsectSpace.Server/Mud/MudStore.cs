using System.Text.Json;
using System.Security.Cryptography;

namespace InsectSpace.Server.Mud;

internal sealed class MudStore : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        IncludeFields = true, RespectRequiredConstructorParameters = true
    };
    private readonly string path;
    private readonly FileStream lease;

    public MudStore(string path)
    {
        this.path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(this.path));
        lease = File.Open(this.path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public MudSave Load()
    {
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length <= 32 || !SHA256.HashData(bytes.AsSpan(32)).AsSpan().SequenceEqual(bytes.AsSpan(0, 32)))
            throw new InvalidDataException("MUD save checksum failed; original file preserved.");
        return JsonSerializer.Deserialize<MudSave>(bytes.AsSpan(32), Json) ??
            throw new InvalidDataException("Empty MUD profile.");
    }

    public void Commit(MudSave state, int? backupSchema = null)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(state, Json);
        string draft = path + ".tmp";
        using (var file = File.Open(draft, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(SHA256.HashData(data));
            file.Write(data);
            file.Flush(flushToDisk: true);
        }
        if (backupSchema.HasValue)
            File.Replace(draft, path, path + $".v{backupSchema}-{Guid.NewGuid():N}.bak");
        else
            File.Move(draft, path, overwrite: true);
    }

    public void Dispose() => lease.Dispose();
}
