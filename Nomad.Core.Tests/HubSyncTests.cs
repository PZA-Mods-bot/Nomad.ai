using System.Net;
using System.Text;
using System.Text.Json;
using Nomad.Core.Hub;
using Nomad.Hub.Contracts;

namespace Nomad.Core.Tests;

public sealed class HubSyncTests
{
    [Theory]
    [InlineData("git@github.com:VlcekM/Nomad.ai.git", "github.com/vlcekm/nomad.ai")]
    [InlineData("https://github.com/VlcekM/Nomad.ai", "github.com/vlcekm/nomad.ai")]
    [InlineData("https://me@github.com/VlcekM/Nomad.ai.git/", "github.com/vlcekm/nomad.ai")]
    [InlineData("ssh://git@gitlab.example.com/group/app.git", "gitlab.example.com/group/app")]
    public void RemotesNormaliseToOneKey(string url, string key) => Assert.Equal(key, ProjectKeys.Normalise(url));

    [Fact]
    public void FetchedFilesKeepTheSessionsLastActivityAsTheirTime()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nomad-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var from = Path.Combine(dir, "download");
            File.WriteAllText(from, "{}");
            var last = new DateTime(2026, 10, 31, 12, 1, 49, DateTimeKind.Utc);
            Stamps.Copy(from, Path.Combine(dir, "s", "session.jsonl"), last);
            Assert.Equal(last, File.GetLastWriteTimeUtc(Path.Combine(dir, "s", "session.jsonl")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CodexUsageIsPerCallWithCachedInputSplitOff()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(file, [
                """{"timestamp":"2026-10-30T09:00:00Z","ordinal":1,"type":"turn_context","payload":{"model":"gpt-6.1-sol"}}""",
                """{"timestamp":"2026-10-30T09:00:01Z","ordinal":2,"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"total_tokens":120},"last_token_usage":{"input_tokens":100,"cached_input_tokens":60,"output_tokens":20,"reasoning_output_tokens":5}}}}""",
                // A repeat (the running total didn't move) is not a new call.
                """{"timestamp":"2026-10-30T09:00:02Z","ordinal":3,"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"total_tokens":120},"last_token_usage":{"input_tokens":100,"cached_input_tokens":60,"output_tokens":20}}}}""",
                """{"timestamp":"2026-10-30T09:00:03Z","ordinal":4,"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"total_tokens":150},"last_token_usage":{"input_tokens":25,"cached_input_tokens":0,"output_tokens":5}}}}""",
            ]);
            var records = UsageExtractor.Codex("t1", file);
            Assert.Equal(2, records.Count);
            Assert.Equal(("o2", "gpt-6.1-sol", 40L, 60L, 20L, 5L), (records[0].MessageId, records[0].Model, records[0].Input, records[0].CacheRead, records[0].Output, records[0].Reasoning));
            Assert.Equal("o4", records[1].MessageId);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void ClaudeUsageCountsEachMessageOnce()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(file, [
                """{"type":"assistant","timestamp":"2026-10-30T09:00:00Z","message":{"id":"msg_1","model":"claude-opus-5-5","usage":{"input_tokens":3,"output_tokens":1,"cache_read_input_tokens":50,"cache_creation_input_tokens":7}}}""",
                """{"type":"assistant","timestamp":"2026-10-30T09:00:01Z","message":{"id":"msg_1","model":"claude-opus-5-5","usage":{"input_tokens":3,"output_tokens":40,"cache_read_input_tokens":50,"cache_creation_input_tokens":7}}}""",
                """{"type":"assistant","timestamp":"2026-10-30T09:00:02Z","message":{"id":"msg_2","model":"<synthetic>","usage":{"input_tokens":0,"output_tokens":0}}}""",
            ]);
            var record = Assert.Single(UsageExtractor.Claude("s1", file));
            Assert.Equal((3L, 40L, 50L, 7L), (record.Input, record.Output, record.CacheRead, record.CacheWrite));
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// A startup timeout leaves the sync loop running so a later pass can succeed.
    /// </summary>
    [Fact]
    public async Task LoopSurvivesStartupInfoTimeoutAndSyncsWhenHubReturns()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nomad-hubsync-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var statePath = Path.Combine(dir, "hub-sync.json");
        var deviceId = Guid.NewGuid();
        var infoAttempts = 0;

        using var handler = new StubHubHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? "";
            if (path.EndsWith("/api/info", StringComparison.Ordinal))
            {
                if (Interlocked.Increment(ref infoAttempts) == 1)
                {
                    // Mimics SocketsHttpHandler.ConnectTimeout: TaskCanceledException whose token is NOT the caller's ct.
                    throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.");
                }

                return JsonResponse(JsonSerializer.Serialize(new HubInfo("4.3.0", deviceId, "TEST-PC", true), HubJson.Default.HubInfo));
            }

            if (path.EndsWith("/api/changes", StringComparison.Ordinal))
            {
                return JsonResponse(JsonSerializer.Serialize(new ChangesDto(1, [], []), HubJson.Default.ChangesDto));
            }

            if (path.EndsWith("/api/leases", StringComparison.Ordinal))
            {
                return JsonResponse("[]");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var client = new HubClient(new Uri("http://127.0.0.1:1/"), "test-secret", handler);
        await using var sync = new HubSync(client, [], statePath, (_, _) => false);

        var unreachable = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var synced = new TaskCompletionSource<SyncProgress>(TaskCreationOptions.RunContinuationsAsynchronously);
        sync.Status += s =>
        {
            if (s.StartsWith("Hub unreachable:", StringComparison.Ordinal))
            {
                unreachable.TrySetResult(s);
            }
        };
        sync.ProgressChanged += p =>
        {
            if (!p.IsSyncing && p.Phase == "Up to date")
            {
                synced.TrySetResult(p);
            }
        };

        try
        {
            sync.Start();
            await unreachable.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var progress = await synced.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal("Up to date", progress.Phase);
            Assert.Equal(deviceId, sync.DeviceId);
            Assert.True(infoAttempts >= 2);
        }
        finally
        {
            await sync.DisposeAsync();
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// A timed-out manual sync reports an error instead of cancellation.
    /// </summary>
    [Fact]
    public async Task SyncNowReportsFailureOnHttpTimeout()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nomad-hubsync-timeout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var statePath = Path.Combine(dir, "hub-sync.json");

        using var handler = new StubHubHandler(_ =>
            throw new TaskCanceledException("Simulated ConnectTimeout"));

        var client = new HubClient(new Uri("http://127.0.0.1:1/"), "test-secret", handler);
        await using var sync = new HubSync(client, [], statePath, (_, _) => false);

        try
        {
            await Assert.ThrowsAsync<TaskCanceledException>(() => sync.SyncNowAsync(CancellationToken.None));
            Assert.False(sync.CurrentProgress.IsSyncing);
            Assert.Equal("Sync failed", sync.CurrentProgress.Phase);
            Assert.Contains("Simulated ConnectTimeout", sync.CurrentProgress.Error);
        }
        finally
        {
            await sync.DisposeAsync();
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// Create a successful JSON response for the test client.
    /// </summary>
    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>
    /// Serve deterministic Hub responses for timeout tests.
    /// </summary>
    private sealed class StubHubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        /// <summary>
        /// Return a scripted response without opening a network connection.
        /// </summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
