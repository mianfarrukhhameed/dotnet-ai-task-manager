using Microsoft.Playwright;

namespace Fistix.TaskManager.WebApp.E2E;

public sealed class PlaywrightFixture : IAsyncLifetime
{
    public IPlaywright Playwright { get; private set; } = null!;
    public bool AppReady { get; private set; }
    public bool GatewayReady { get; private set; }

    public async Task InitializeAsync()
    {
        AppReady = await E2EEnvironment.IsReachableAsync(E2EEnvironment.BaseUrl);
        GatewayReady = await E2EEnvironment.IsReachableAsync(E2EEnvironment.ApiUrl + "/swagger");
        if (!AppReady && !GatewayReady)
        {
            return;
        }

        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        if (AppReady && E2EEnvironment.HasUserA)
        {
            await AuthSetup.EnsureStorageStatesAsync(Playwright);
        }
    }

    public async Task DisposeAsync()
    {
        Playwright?.Dispose();
        await Task.CompletedTask;
    }

    public async Task<IBrowser> LaunchAsync()
        => await Playwright.Chromium.LaunchAsync(new() { Headless = true });

    public async Task<IPage> NewPageAsync(IBrowser browser, string? storageState = null)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            StorageStatePath = storageState
        });
        return await context.NewPageAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class PlaywrightCollection : ICollectionFixture<PlaywrightFixture>
{
    public const string Name = "playwright";
}
