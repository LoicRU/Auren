using System.IO.Pipes;

namespace Auren.Contracts;

/// <summary>
/// Shared client-side loop for a child process (Session Agent / Audio /
/// Tools / UI). Each child's Program.cs is just this call plus its own
/// command handler — the boring IPC plumbing (handshake, heartbeat,
/// graceful shutdown) lives in exactly one place, per capability 002
/// ("Convention une fonction métier = un fichier": the business logic —
/// the handler — is isolated from the transport).
/// </summary>
public static class ChildRuntime
{
    public static async Task RunAsync(
        ProcessRole role,
        string pipeName,
        Func<CommandPayload, Task<CommandResultPayload>> onCommand,
        CancellationToken ct)
    {
        var logger = new StructuredLogger(role);

        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

        try
        {
            await pipe.ConnectAsync(5000, ct);
        }
        catch (TimeoutException)
        {
            logger.Error("Failed to connect to Core within timeout; exiting.");
            Environment.Exit(1);
            return;
        }

        // Handshake: announce ourselves and wait for the Core to ack.
        await PipeChannel.WriteMessageAsync(pipe, IpcMessage.New(role, ProcessRole.Core, IpcMessageType.Hello), ct);
        var ack = await PipeChannel.ReadMessageAsync(pipe, ct);
        if (ack is null || ack.Type != IpcMessageType.HelloAck)
        {
            logger.Error("Handshake failed: no HelloAck from Core.");
            Environment.Exit(1);
            return;
        }
        logger.Info("Connected to Core.", ack.CorrelationId);

        while (!ct.IsCancellationRequested)
        {
            IpcMessage? msg;
            try
            {
                msg = await PipeChannel.ReadMessageAsync(pipe, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (IOException)
            {
                logger.Warn("Pipe broken; Core likely gone. Exiting.");
                break;
            }

            if (msg is null)
            {
                logger.Warn("Core closed the pipe. Exiting.");
                break;
            }

            switch (msg.Type)
            {
                case IpcMessageType.Heartbeat:
                    await PipeChannel.WriteMessageAsync(
                        pipe,
                        IpcMessage.New(role, ProcessRole.Core, IpcMessageType.HeartbeatAck) with { CorrelationId = msg.CorrelationId },
                        ct);
                    break;

                case IpcMessageType.Command:
                    var command = PipeChannel.ReadPayload<CommandPayload>(msg);
                    if (command is null)
                    {
                        logger.Warn("Received Command message with unparseable payload.", msg.CorrelationId);
                        break;
                    }

                    logger.Info($"Executing action '{command.Action}'.", msg.CorrelationId);
                    CommandResultPayload result;
                    try
                    {
                        result = await onCommand(command);
                    }
                    catch (Exception ex)
                    {
                        result = new CommandResultPayload { Success = false, Error = ex.Message };
                    }

                    await PipeChannel.WriteMessageAsync(
                        pipe,
                        IpcMessage.New(role, ProcessRole.Core, IpcMessageType.CommandResult, PipeChannel.WritePayload(result))
                            with
                        { CorrelationId = msg.CorrelationId },
                        ct);
                    break;

                case IpcMessageType.Shutdown:
                    logger.Info("Shutdown requested by Core. Exiting cleanly.", msg.CorrelationId);
                    return;

                default:
                    logger.Warn($"Unhandled message type {msg.Type}.", msg.CorrelationId);
                    break;
            }
        }
    }
}
