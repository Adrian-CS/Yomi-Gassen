using Microsoft.JSInterop;

namespace YomiGassen.Client.Game;

/// <summary>Lo poco que hace falta del navegador; ver wwwroot/js/yomi.js.</summary>
public interface IBrowser
{
    ValueTask<string?> LoadAsync(string key);
    ValueTask SaveAsync(string key, string value);

    /// <summary>¿La entrada principal es táctil?</summary>
    ValueTask<bool> IsTouchAsync();

    /// <returns><c>false</c> si el navegador no lo permite.</returns>
    ValueTask<bool> CopyAsync(string text);
}

public sealed class Browser(IJSRuntime js) : IBrowser
{
    public ValueTask<string?> LoadAsync(string key) => js.InvokeAsync<string?>("yomi.load", key);
    public ValueTask SaveAsync(string key, string value) => js.InvokeVoidAsync("yomi.save", key, value);
    public ValueTask<bool> IsTouchAsync() => js.InvokeAsync<bool>("yomi.isTouch");
    public ValueTask<bool> CopyAsync(string text) => js.InvokeAsync<bool>("yomi.copy", text);
}
