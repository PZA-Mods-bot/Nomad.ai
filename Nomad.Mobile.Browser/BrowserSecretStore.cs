using Nomad.Mobile.Hub;

namespace Nomad.Mobile.Browser;

/// <summary>
/// Stores enrollment values in the browser's localStorage under a Nomad prefix.
/// Anyone with access to this browser profile can use the saved session until signed out.
/// </summary>
internal sealed class BrowserSecretStore : ISecretStore
{
    /// <summary>
    /// Namespace for Nomad keys on the current origin.
    /// </summary>
    private const string Prefix = "nomad.mobile.";

    /// <summary>
    /// Read an enrollment value from this browser profile.
    /// </summary>
    public string? Get(string key) => BrowserInterop.StorageGet(Prefix + key);

    /// <summary>
    /// Save an enrollment value in this browser profile.
    /// </summary>
    public void Set(string key, string value) => BrowserInterop.StorageSet(Prefix + key, value);

    /// <summary>
    /// Remove a stored enrollment value.
    /// </summary>
    public void Remove(string key) => BrowserInterop.StorageRemove(Prefix + key);
}
