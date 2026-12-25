using System.Globalization;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using YomiGassen.Client;
using YomiGassen.Client.Game;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");

// Vacío cuando el servidor cuelga del mismo dominio; en desarrollo apunta a otro puerto.
var apiBase = builder.Configuration["ApiBaseUrl"];
var api = new Uri(string.IsNullOrEmpty(apiBase) ? builder.HostEnvironment.BaseAddress : apiBase);

builder.Services.AddLocalization();
builder.Services.AddSingleton(new HttpClient { BaseAddress = api });
builder.Services.AddSingleton<IBrowser, Browser>();
builder.Services.AddSingleton<GameClient>();
builder.Services.AddSingleton<RankingClient>();

var host = builder.Build();
var culture = Languages.Resolve(
    await host.Services.GetRequiredService<IBrowser>().LoadAsync(Languages.StorageKey), CultureInfo.CurrentCulture);
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

await host.Services.GetRequiredService<IJSRuntime>().InvokeVoidAsync("yomi.setLanguage", culture.Name);

await host.RunAsync();
