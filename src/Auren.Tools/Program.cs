using Auren.Contracts;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: Auren.Tools <pipeName>");
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

await ChildRuntime.RunAsync(
    ProcessRole.Tools,
    args[0],
    onCommand: async command =>
    {
        // Placeholder. Real tool execution (file ops, web, dev tools, etc.)
        // plugs in here behind explicit, typed actions — never a generic
        // "run arbitrary code" hook, per Policy Engine requirements.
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
