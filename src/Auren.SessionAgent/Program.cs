using Auren.Contracts;

// Args: [0] = pipe name provided by Core.
if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: Auren.SessionAgent <pipeName>");
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

await ChildRuntime.RunAsync(
    ProcessRole.SessionAgent,
    args[0],
    onCommand: async command =>
    {
        // Placeholder business logic. Real Session Agent work (capability
        // 050+: sessions conversationnelles, continuation, etc.) plugs in
        // here — the transport/handshake code never changes.
        await Task.Delay(10);
        return command.Action switch
        {
            "ping" => new CommandResultPayload { Success = true, ResultJson = "\"pong\"" },
            "crash" => throw new InvalidOperationException("simulated crash for testing"),
            _ => new CommandResultPayload { Success = false, Error = $"Unknown action '{command.Action}'." }
        };
    },
    cts.Token);

return 0;
