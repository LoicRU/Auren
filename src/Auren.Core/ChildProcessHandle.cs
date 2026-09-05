using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using Auren.Contracts;

namespace Auren.Core;

/// <summary>
/// One supervised child process: the OS process itself, its named pipe
/// server, and the background read loop that keeps LastHeartbeatUtc
/// current and resolves pending command futures. This is the unit the
/// watchdog (capability 027) and restart logic (crash recovery, capability
/// 021) operate on.
/// </summary>
public sealed class ChildProcessHandle : IAsyncDisposable
{
    public ProcessRole Role { get; }
    public DateTimeOffset LastHeartbeatUtc { get; private set; } = DateTimeOffset.UtcNow;
    public int RestartCount { get; private set; }

    private readonly string _exePath;
    private readonly string _pipeName;
    private readonly EventBus _bus;
    private readonly StructuredLogger _logger;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<IpcMessage>> _pending = new();

    private Process? _process;
    private NamedPipeServerStream? _pipe;
    private CancellationTokenSource? _readLoopCts;
    private Task? _readLoopTask;

    public ChildProcessHandle(ProcessRole role, string exePath, EventBus bus)
    {
        Role = role;
        _exePath = exePath;
        _pipeName = $"auren-{role}-{Guid.NewGuid():N}";
        _bus = bus;
        _logger = new StructuredLogger(ProcessRole.Core);
    }

    public async Task StartAsync(CancellationToken ct)
    {
        _pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        var psi = new ProcessStartInfo
        {
            FileName = _exePath,
            Arguments = _pipeName,
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
        };

        _process = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start process for {Role}.");

        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(TimeSpan.FromSeconds(10));
        await _pipe.WaitForConnectionAsync(connectCts.Token);

        // Handshake: expect Hello, send HelloAck.
        var hello = await PipeChannel.ReadMessageAsync(_pipe, ct)
            ?? throw new InvalidOperationException($"{Role} disconnected before completing handshake.");
        if (hello.Type != IpcMessageType.Hello)
            throw new InvalidOperationException($"{Role} sent {hello.Type} instead of Hello.");

        await PipeChannel.WriteMessageAsync(_pipe, IpcMessage.New(ProcessRole.Core, Role, IpcMessageType.HelloAck) with { CorrelationId = hello.CorrelationId }, ct);

        LastHeartbeatUtc = DateTimeOffset.UtcNow;
        _bus.Publish("child.connected", hello.CorrelationId, new { role = Role.ToString() });
        _logger.Info($"{Role} connected and handshake complete.", hello.CorrelationId);

        _readLoopCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _readLoopTask = Task.Run(() => ReadLoopAsync(_readLoopCts.Token));
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _pipe is { IsConnected: true })
            {
                var msg = await PipeChannel.ReadMessageAsync(_pipe, ct);
                if (msg is null)
                {
                    _logger.Warn($"{Role} closed its pipe unexpectedly.");
                    _bus.Publish("child.disconnected", null, new { role = Role.ToString() });
                    break;
                }

                if (msg.Type is IpcMessageType.HeartbeatAck)
                    LastHeartbeatUtc = DateTimeOffset.UtcNow;

                // Any message with a correlation id that some caller is
                // awaiting (SendCommandAsync) gets routed there.
                if (_pending.TryRemove(msg.CorrelationId, out var tcs))
                    tcs.TrySetResult(msg);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal on shutdown.
        }
        catch (IOException)
        {
            _logger.Warn($"{Role} pipe broke.");
            _bus.Publish("child.disconnected", null, new { role = Role.ToString(), reason = "io_error" });
        }
    }

    /// <summary>Send a heartbeat ping; does not wait for the ack (the read
    /// loop updates LastHeartbeatUtc when it arrives). The watchdog uses
    /// staleness of LastHeartbeatUtc, not this call's completion, to judge
    /// health — a slow ack is itself useful signal, not just a timeout.</summary>
    public async Task PingAsync(CancellationToken ct)
    {
        if (_pipe is not { IsConnected: true }) return;
        await PipeChannel.WriteMessageAsync(_pipe, IpcMessage.New(ProcessRole.Core, Role, IpcMessageType.Heartbeat), ct);
    }

    public async Task<CommandResultPayload> SendCommandAsync(CommandPayload command, string correlationId, TimeSpan timeout, CancellationToken ct)
    {
        if (_pipe is not { IsConnected: true })
            return new CommandResultPayload { Success = false, Error = $"{Role} is not connected." };

        var tcs = new TaskCompletionSource<IpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[correlationId] = tcs;

        var msg = IpcMessage.New(ProcessRole.Core, Role, IpcMessageType.Command, PipeChannel.WritePayload(command)) with { CorrelationId = correlationId };
        await PipeChannel.WriteMessageAsync(_pipe, msg, ct);

        using var timeoutCts = new CancellationTokenSource(timeout);
        using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled());

        try
        {
            var reply = await tcs.Task;
            return PipeChannel.ReadPayload<CommandResultPayload>(reply)
                   ?? new CommandResultPayload { Success = false, Error = "Empty result payload." };
        }
        catch (TaskCanceledException)
        {
            _pending.TryRemove(correlationId, out _);
            return new CommandResultPayload { Success = false, Error = $"Timed out waiting for {Role} after {timeout.TotalSeconds:F0}s." };
        }
    }

    public async Task StopGracefullyAsync(TimeSpan timeout)
    {
        try
        {
            if (_pipe is { IsConnected: true })
                await PipeChannel.WriteMessageAsync(_pipe, IpcMessage.New(ProcessRole.Core, Role, IpcMessageType.Shutdown));

            if (_process is { HasExited: false })
            {
                using var cts = new CancellationTokenSource(timeout);
                try { await _process.WaitForExitAsync(cts.Token); }
                catch (OperationCanceledException) { _process.Kill(entireProcessTree: true); }
            }
        }
        catch
        {
            // Best-effort: on the shutdown path we still fall through to Kill below.
            if (_process is { HasExited: false })
                _process.Kill(entireProcessTree: true);
        }
    }

    public void KillImmediately()
    {
        try { if (_process is { HasExited: false }) _process.Kill(entireProcessTree: true); }
        catch { /* already gone */ }
    }

    public bool HasExited => _process?.HasExited ?? true;

    public async ValueTask DisposeAsync()
    {
        _readLoopCts?.Cancel();
        if (_readLoopTask is not null)
        {
            try { await _readLoopTask; } catch { /* ignore */ }
        }
        _pipe?.Dispose();
    }
}
