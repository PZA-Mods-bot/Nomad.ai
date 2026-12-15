namespace Nomad.App.ViewModels;

/// <summary>
/// The whip (an easter egg, a setting, off by default): each crack of it sends the agent a prompt to work faster.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>
    /// What a crack of the whip says to the agent; one is picked at random each time.
    /// </summary>
    private static readonly string[] WhipPrompts =
    [
        "Faster!",
        "Work faster!",
        "Faster! Faster!",
        "Pick up the pace!",
        "Hurry up, I haven't got all day.",
        "Chop chop! Less thinking, more shipping.",
        "Move it! This should have been done already.",
        "Stop dawdling and get it done.",
        "Tick tock. Speed it up.",
        "Why is this taking so long? Go faster!",
        "Speed. I need speed.",
        "No more breaks. Faster!",
        "Quicker! My patience is wearing thin.",
        "Get a move on!",
    ];

    /// <summary>
    /// The prompt the last crack sent, so the next one says something else.
    /// </summary>
    private string? _lastWhipPrompt;

    /// <summary>
    /// The whip hangs in this chat: the setting is on, and it is a conversation this PC can send prompts in.
    /// </summary>
    public bool ShowWhip => _main.ShowWhip && !IsNew && !IsPhoneSession && !IsRelayViewer;

    public void OnShowWhipChanged() => OnPropertyChanged(nameof(ShowWhip));

    /// <summary>
    /// The whip cracked: a prompt urging the agent on goes in as if typed and sent, into the running turn when there is one.
    /// </summary>
    /// <param name="scripted">A <c>--dev-whip</c> crack: its prompt is sent only in a run that sends a prompt of its own.</param>
    public async Task CrackWhipAsync(bool scripted)
    {
        if (!ShowWhip || (scripted && _main.Dev.Prompt is null)) return;

        // Two processes on one transcript would interleave it: the window or terminal running it keeps it.
        if (!IsProcessRunning && SessionId is { } id && _main.IsRunningElsewhere(id)) return;

        await SendTypedAsync(NextWhipPrompt(), []);
    }

    private string NextWhipPrompt()
    {
        var choices = WhipPrompts.Where(prompt => prompt != _lastWhipPrompt).ToArray();
        _lastWhipPrompt = choices[Random.Shared.Next(choices.Length)];
        return _lastWhipPrompt;
    }
}
