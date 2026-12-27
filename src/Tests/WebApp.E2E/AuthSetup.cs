using Microsoft.Playwright;

namespace Fistix.TaskManager.WebApp.E2E;

internal static class AuthSetup
{
    public static async Task EnsureStorageStatesAsync(IPlaywright playwright)
    {
        Directory.CreateDirectory(E2EEnvironment.AuthDirectory);
        if (E2EEnvironment.HasUserA)
        {
            await LoginAndSaveAsync(playwright, E2EEnvironment.UserA!, E2EEnvironment.PasswordA!, E2EEnvironment.StorageStateA);
        }

        if (E2EEnvironment.HasUserB)
        {
            await LoginAndSaveAsync(playwright, E2EEnvironment.UserB!, E2EEnvironment.PasswordB!, E2EEnvironment.StorageStateB);
        }
    }

    public static async Task LoginAndSaveAsync(IPlaywright playwright, string user, string password, string storagePath)
    {
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var context = await browser.NewContextAsync(new() { IgnoreHTTPSErrors = true });
        var page = await context.NewPageAsync();
        await LoginAsync(page, user, password);
        await context.StorageStateAsync(new() { Path = storagePath });
        await context.CloseAsync();
    }

    public static async Task LoginAsync(IPage page, string user, string password)
    {
        await page.GotoAsync(E2EEnvironment.BaseUrl + "/");
        var login = page.GetByTestId("login-button");
        if (await login.CountAsync() > 0)
        {
            await login.ClickAsync();
        }

        await page.WaitForURLAsync(
            url => url.Contains("auth0.com", StringComparison.OrdinalIgnoreCase)
                   || url.Contains("/authentication/", StringComparison.OrdinalIgnoreCase)
                   || url.StartsWith(E2EEnvironment.BaseUrl, StringComparison.OrdinalIgnoreCase),
            new() { Timeout = 30000 });

        if (page.Url.Contains("auth0.com", StringComparison.OrdinalIgnoreCase))
        {
            var username = page.Locator("input[name='username'], input[name='email'], input#username, input[type='email']").First;
            await username.FillAsync(user);
            var continueButton = page.Locator("button[type='submit'], button[name='action']").First;
            if (await page.Locator("input[name='password'], input#password, input[type='password']").CountAsync() == 0)
            {
                await continueButton.ClickAsync();
            }

            var passwordInput = page.Locator("input[name='password'], input#password, input[type='password']").First;
            await passwordInput.WaitForAsync();
            await passwordInput.FillAsync(password);
            await page.Locator("button[type='submit'], button[name='action']").First.ClickAsync();
        }

        await page.GetByTestId("dashboard-title").WaitForAsync(new() { Timeout = 45000 });
    }
}
