using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace InsectSpace.Server.Gm;

// One bounded request per connection. The pipe never executes gameplay on an I/O thread.
internal sealed class GmPipe : IDisposable
{
    private sealed record Pending(string Command, TaskCompletionSource<GmReply> Completion);
    private readonly CancellationTokenSource stop = new();
    private readonly NamedPipeServerStream pipe;
    private readonly Task worker;
    private Pending pending;
    private static string Name(int port) => "InsectSpace.LocalMud.GM.1." + port;

    public GmPipe(int port)
    {
        pipe = new NamedPipeServerStream(Name(port), PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
        worker = Listen();
    }

    private async Task Listen()
    {
        while (!stop.IsCancellationRequested)
        {
            bool accepted = false;
            try
            {
                await pipe.WaitForConnectionAsync(stop.Token);
                accepted = true;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                timeout.CancelAfter(5000);
                var command = Encoding.UTF8.GetString(await Read(pipe, 1024, timeout.Token));
                var request = new Pending(command, new(TaskCreationOptions.RunContinuationsAsynchronously));
                Interlocked.Exchange(ref pending, request);
                var reply = await request.Completion.Task.WaitAsync(stop.Token);
                await Write(pipe, JsonSerializer.SerializeToUtf8Bytes(reply, JsonSerializerOptions.Web), timeout.Token);
                // Disconnect on Windows discards unread bytes. Wait for the reader to close first.
                if (await pipe.ReadAsync(new byte[1], timeout.Token) != 0)
                    throw new InvalidDataException("Expected one GM command per connection.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException)
            {
                // A disconnected GM never stops the player service or retries a mutation.
            }
            finally
            {
                // IsConnected becomes false on EOF, but a broken Windows pipe still needs Disconnect.
                if (accepted) pipe.Disconnect();
            }
        }
    }

    public void Tick(Func<string, GmReply> execute)
    {
        if (worker.IsFaulted) worker.GetAwaiter().GetResult();
        var request = Interlocked.Exchange(ref pending, null);
        if (request != null) request.Completion.SetResult(execute(request.Command));
    }

    public static async Task<GmReply> Send(int port, string command)
    {
        using var client = new NamedPipeClientStream(".", Name(port), PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var timeout = new CancellationTokenSource(7000);
        await client.ConnectAsync(2000, timeout.Token);
        await Write(client, Encoding.UTF8.GetBytes(command), timeout.Token);
        return JsonSerializer.Deserialize<GmReply>(await Read(client, 256 * 1024, timeout.Token), JsonSerializerOptions.Web) ??
            throw new InvalidDataException("Missing GM response.");
    }

    private static async Task<byte[]> Read(Stream stream, int maximum, CancellationToken token)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, token);
        int count = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (count < 0 || count > maximum) throw new InvalidDataException("Oversized GM message.");
        byte[] bytes = new byte[count];
        await stream.ReadExactlyAsync(bytes, token);
        return bytes;
    }

    private static async Task Write(Stream stream, byte[] payload, CancellationToken token)
    {
        var buffer = new byte[payload.Length + 4];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, payload.Length);
        payload.CopyTo(buffer, 4);
        await stream.WriteAsync(buffer, token);
    }

    public void Dispose()
    {
        stop.Cancel();
        try { worker.GetAwaiter().GetResult(); }
        finally { pipe.Dispose(); stop.Dispose(); }
    }
}
