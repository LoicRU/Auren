using System.Net.Http;
using System.Net.Sockets;
using Auren.Contracts;
using Auren.Contracts.ModelRouting;
using Auren.Contracts.Sqlite;

internal static class OllamaFailureChecks
{
    public static async Task<(bool, string)> UnreachableAsync()
    {
        using var client = new HttpClient(new StubHandler(_ => Task.FromException<HttpResponseMessage>(
            new HttpRequestException("Connection refused", new SocketException((int)SocketError.ConnectionRefused)))));
        var provider = new OllamaProvider(client, "llama3");

        var result = await provider.CompleteAsync(new ModelRequest { Prompt = "hi" }, CancellationToken.None);
        var ok = !result.Success && result.Error?.StartsWith("ollama_unreachable:", StringComparison.Ordinal) == true;
        return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
    }

    public static async Task<(bool, string)> CallerCancellationAsync()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new HttpClient(new StubHandler(ct =>
        {
            entered.SetResult();
            return WaitUntilCancelledAsync(ct);
        }));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var provider = new OllamaProvider(client, "llama3");

        var completion = provider.CompleteAsync(new ModelRequest { Prompt = "hi" }, cts.Token);
        await entered.Task.WaitAsync(cts.Token);
        cts.Cancel();

        try
        {
            var result = await completion.WaitAsync(TimeSpan.FromSeconds(5));
            var ok = !result.Success && result.Error == "ollama_cancelled" && result.ProviderUsed == "llama3";
            return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
        }
        catch (OperationCanceledException)
        {
            return (false, "caller cancellation escaped CompleteAsync");
        }
    }

    public static async Task<(bool, string)> HttpTimeoutAsync()
    {
        using var client = new HttpClient(new StubHandler(WaitUntilCancelledAsync))
        {
            Timeout = TimeSpan.FromMilliseconds(50)
        };
        var provider = new OllamaProvider(client, "llama3");

        var result = await provider.CompleteAsync(new ModelRequest { Prompt = "hi" }, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));
        var ok = !result.Success && result.Error == "timeout";
        return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
    }

    public static async Task<(bool, string)> RouterTimeoutAsync()
    {
        using var log = new StringWriter();
        var logger = new StructuredLogger(ProcessRole.Core, log);
        using var db = new SqliteDatabase(":memory:");
        CoreMigrations.ApplyAll(db, logger);
        var killSwitch = new KillSwitch(db, logger);
        var freeze = new EmergencyFreeze(db, logger);
        var policy = new PolicyEngine(db, logger, killSwitch, freeze);
        const string providerName = "ollama-test";
        policy.GrantPermanent(ProcessRole.SessionAgent, "model:" + providerName, ["complete"], RiskLevel.Low, "test");

        var auditPath = Path.GetTempFileName();
        try
        {
            var auditLog = new AuditLog(auditPath, logger);
            var router = new ModelRouter(policy, freeze, auditLog, logger, localProviderTimeout: TimeSpan.FromMilliseconds(50));
            using var client = new HttpClient(new StubHandler(WaitUntilCancelledAsync));
            var provider = new OllamaProvider(client, "llama3");
            router.RegisterProvider(new ModelProviderProfile
            {
                Name = providerName, Location = ProviderLocation.Local, TypicalLatency = TimeSpan.FromSeconds(1),
                QualityScore = 0.5, CostPerCall = 0.0, HandlesConfidentialData = true,
            }, provider);

            var result = await router.RouteAsync(ProcessRole.SessionAgent, new ModelRequest { Prompt = "hi" }, CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(5));
            var ok = !result.Success && result.Error == "all_providers_failed"
                && log.ToString().Contains("timed out after", StringComparison.Ordinal);
            return (ok, ok ? "" : "router did not log an attempt timeout");
        }
        finally
        {
            File.Delete(auditPath);
        }
    }

    private static async Task<HttpResponseMessage> WaitUntilCancelledAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        throw new InvalidOperationException("An infinite wait unexpectedly completed.");
    }

    private sealed class StubHandler(Func<CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(ct);
    }
}
