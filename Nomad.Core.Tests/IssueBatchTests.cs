using Nomad.Core.Git;

namespace Nomad.Core.Tests;

/// <summary>
/// Batch scope and instructions, without launching a session or touching GitHub.
/// </summary>
public class IssueBatchTests
{
    /// <summary>
    /// Fixture with metadata that must never become part of the task instructions.
    /// </summary>
    private static WorkItem Issue(int id) =>
        new(WorkKind.Issue, id, "untrusted title", $"https://github.com/acme/demo/issues/{id}", "author", DateTimeOffset.UtcNow, []);

    /// <summary>
    /// One prompt contains the exact scoped links, oldest first, and the selected limits.
    /// </summary>
    [Fact]
    public void PromptIncludesOnlySelectedLinksAndExecutionSettings()
    {
        var prompt = IssueBatch.Compose("Acme/Demo", [Issue(25), Issue(2), Issue(2)], "worker-model", 7, "Custom instructions");

        Assert.Contains("worker-model", prompt);
        Assert.Contains("at most 7 workers", prompt);
        Assert.Contains("Custom instructions", prompt);
        Assert.DoesNotContain("untrusted title", prompt);
        Assert.EndsWith(Issue(2).Url + "\n" + Issue(25).Url, prompt);
    }

    /// <summary>
    /// Reject launches with no issues, mixed projects, pull requests, or invalid limits.
    /// </summary>
    [Fact]
    public void InvalidSelectionsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => IssueBatch.Compose("acme/demo", [], "model", 1, "Fix"));
        Assert.Throws<ArgumentException>(() => IssueBatch.Compose("acme/other", [Issue(1)], "model", 1, "Fix"));
        var pr = Issue(1) with { Kind = WorkKind.PullRequest };
        Assert.Throws<ArgumentException>(() => IssueBatch.Compose("acme/demo", [pr], "model", 1, "Fix"));
        Assert.Throws<ArgumentOutOfRangeException>(() => IssueBatch.Compose("acme/demo", [Issue(1)], "model", 0, "Fix"));
    }

    /// <summary>
    /// A project preset overrides the shared one for just that project.
    /// </summary>
    [Fact]
    public void ProjectPresetOverridesGlobalAndBuiltInPresets()
    {
        var projects = new Dictionary<string, string> { ["acme/demo"] = "local" };

        Assert.Equal("local", IssueBatch.Preset("Acme/Demo", projects, "global"));
        Assert.Equal("global", IssueBatch.Preset("other/demo", projects, "global"));
        Assert.Equal(IssueBatch.BugSweep, IssueBatch.Preset("other/demo", projects, null));
    }
}
