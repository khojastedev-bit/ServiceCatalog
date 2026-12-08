using System.Diagnostics;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.FileProviders;
using MudBlazor.Services;
using ServiceCatalog.Catalog;
using ServiceCatalog.Components;

namespace ServiceCatalog.Cli;

/// <summary>Serves the catalog UI locally. Only the loopback interface is bound.</summary>
public static class WebHost
{
    public static async Task<int> RunAsync(string configDir, CommandLineOptions options)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [],
            // The tool runs from the NuGet cache; its static files live next to the assembly, not in the caller's folder.
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.WebHost.UseUrls($"http://127.0.0.1:{options.Port}");
        // A build (not publish) output, e.g. `dotnet run`, serves wwwroot and package assets from their source folders.
        var assembly = typeof(WebHost).Assembly.GetName().Name;
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, $"{assembly}.staticwebassets.runtime.json"))) builder.WebHost.UseStaticWebAssets();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddSingleton(new DocumentLibrary(configDir));
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        builder.Services.AddMudServices();

        var app = builder.Build();
        if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error", createScopeForErrors: true);
        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAntiforgery();
        app.MapStaticAssets();

        var overview = Path.Combine(configDir, "ArchitectureOverview");
        if (Directory.Exists(overview))
        {
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(overview), RequestPath = "/ArchitectureOverview" });
        }

        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

        await app.StartAsync();
        var url = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        // --doc opens that document; the page reads it from the query string.
        if (options.Doc is not null) url = $"{url.TrimEnd('/')}/?doc={Uri.EscapeDataString(options.Doc)}";
        Console.WriteLine($"Service Catalog: {url}");
        Console.WriteLine($"Config folder:   {configDir}");
        Console.WriteLine("Press Ctrl+C to stop.");
        if (options.OpenBrowser)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception error) { Console.WriteLine($"Open {url} in a browser ({error.Message})."); }
        }
        await app.WaitForShutdownAsync();
        return 0;
    }
}
