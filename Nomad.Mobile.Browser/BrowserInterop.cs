using System.Runtime.InteropServices.JavaScript;

namespace Nomad.Mobile.Browser;

/// <summary>
/// Browser services exposed to the WebAssembly application.
/// </summary>
internal static partial class BrowserInterop
{
    /// <summary>
    /// Module shared by the JavaScript imports.
    /// </summary>
    private const string ModuleName = "nomadBrowser";

    /// <summary>
    /// Import the JavaScript module before accessing browser services.
    /// </summary>
    public static Task InitializeAsync() => JSHost.ImportAsync(ModuleName, "../nomad-browser.js");

    /// <summary>
    /// Origin serving the current page.
    /// </summary>
    [JSImport("getOrigin", ModuleName)]
    public static partial string GetOrigin();

    /// <summary>
    /// Remove the startup indicator once Avalonia is ready.
    /// </summary>
    [JSImport("hideLoading", ModuleName)]
    public static partial void HideLoading();

    /// <summary>
    /// Read a value from the current origin's storage.
    /// </summary>
    [JSImport("storageGet", ModuleName)]
    public static partial string? StorageGet(string key);

    /// <summary>
    /// Write a value in the current origin's storage.
    /// </summary>
    [JSImport("storageSet", ModuleName)]
    public static partial void StorageSet(string key, string value);

    /// <summary>
    /// Delete a value from the current origin's storage.
    /// </summary>
    [JSImport("storageRemove", ModuleName)]
    public static partial void StorageRemove(string key);

    /// <summary>
    /// Register the bytes for download and return the browser handle.
    /// </summary>
    [JSImport("saveDownload", ModuleName)]
    public static partial string SaveDownload(string name, string mimeType, byte[] bytes);

    /// <summary>
    /// Download a previously saved file again.
    /// </summary>
    [JSImport("triggerDownload", ModuleName)]
    public static partial bool TriggerDownload(string id);

    /// <summary>
    /// Copy the supplied text using the browser clipboard.
    /// </summary>
    [JSImport("copyText", ModuleName)]
    public static partial Task CopyTextAsync(string text);
}
