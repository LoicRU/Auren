using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Auren.Contracts;

/// <summary>
/// Length-prefixed JSON framing over a PipeStream, shared by both ends of
/// the IPC channel. Using System.IO.Pipes rather than a raw socket keeps
/// this portable across Windows named pipes and Unix domain sockets
/// without any code difference — capability 001 explicitly asks for the
/// business logic to be isolated from OS-specific adapters, and the BCL
/// already gives us that abstraction here for free.
///
/// Wire format: [4-byte little-endian length][UTF-8 JSON payload].
/// </summary>
public static class PipeChannel
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public static async Task WriteMessageAsync(PipeStream pipe, IpcMessage message, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        var lenPrefix = BitConverter.GetBytes(bytes.Length);

        await pipe.WriteAsync(lenPrefix, ct);
        await pipe.WriteAsync(bytes, ct);
        await pipe.FlushAsync(ct);
    }

    public static async Task<IpcMessage?> ReadMessageAsync(PipeStream pipe, CancellationToken ct = default)
    {
        var lenBuf = new byte[4];
        var read = await ReadExactAsync(pipe, lenBuf, ct);
        if (!read) return null;

        var len = BitConverter.ToInt32(lenBuf, 0);
        if (len <= 0 || len > 16 * 1024 * 1024)
            throw new InvalidDataException($"Refusing to read IPC frame of implausible size {len} bytes.");

        var payloadBuf = new byte[len];
        read = await ReadExactAsync(pipe, payloadBuf, ct);
        if (!read) return null;

        var json = Encoding.UTF8.GetString(payloadBuf);
        return JsonSerializer.Deserialize<IpcMessage>(json, JsonOptions);
    }

    /// <summary>Deserialize a typed payload out of an IpcMessage's PayloadJson.
    /// Returns default if PayloadJson is null — callers must check.</summary>
    public static T? ReadPayload<T>(IpcMessage message) =>
        message.PayloadJson is null
            ? default
            : JsonSerializer.Deserialize<T>(message.PayloadJson, JsonOptions);

    public static string WritePayload<T>(T payload) =>
        JsonSerializer.Serialize(payload, JsonOptions);

    private static async Task<bool> ReadExactAsync(PipeStream pipe, byte[] buffer, CancellationToken ct)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var n = await pipe.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (n == 0) return false; // pipe closed mid-frame
            offset += n;
        }
        return true;
    }
}
