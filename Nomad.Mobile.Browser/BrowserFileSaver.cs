namespace Nomad.Mobile.Browser;

/// <summary>
/// Saves files sent by an agent by triggering a browser download.
/// </summary>
internal sealed class BrowserFileSaver : IFileSaver
{
    /// <summary>
    /// Download started by the most recent save.
    /// </summary>
    private string? _justDownloaded;

    /// <summary>
    /// Location shown after saving a file.
    /// </summary>
    public string Where => "your browser's Downloads";

    /// <summary>
    /// Buffer the incoming file and start its browser download.
    /// </summary>
    public async Task<string> SaveAsync(string name, string type, Stream content, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var id = BrowserInterop.SaveDownload(name, type, buffer.ToArray());
        _justDownloaded = id;
        return id;
    }

    /// <summary>
    /// Repeat a download unless saving already triggered it.
    /// </summary>
    public bool Open(string saved, string type)
    {
        if (string.Equals(_justDownloaded, saved, StringComparison.Ordinal))
        {
            _justDownloaded = null;
            return true;
        }

        return BrowserInterop.TriggerDownload(saved);
    }
}
