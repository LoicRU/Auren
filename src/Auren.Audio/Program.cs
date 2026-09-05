using Auren.Contracts;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: Auren.Audio <pipeName>");
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

await ChildRuntime.RunAsync(
    ProcessRole.Audio,
    args[0],
    onCommand: async command =>
    {
        // Placeholder. Real STT/streaming/VAD/TTS work (capabilities 038-046)
        // plugs in here, likely by shelling out to a local Python/ML
        // sidecar process — this process stays the thin, typed IPC boundary.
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
