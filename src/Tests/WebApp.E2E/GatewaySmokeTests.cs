using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Playwright;
using Xunit;

namespace Fistix.TaskManager.WebApp.E2E;

[Collection(PlaywrightCollection.Name)]
public sealed class GatewaySmokeTests
{
    private readonly PlaywrightFixture _fixture;

    public GatewaySmokeTests(PlaywrightFixture fixture) => _fixture = fixture;

    [SkippableFact]
    public async Task Swagger_IsServedThroughGateway()
    {
        Skip.IfNot(_fixture.GatewayReady, "Gateway is not reachable at " + E2EEnvironment.ApiUrl);
        using var client = CreateClient();
        var response = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SkippableFact]
    public async Task TodosAndKnowledge_RequireAuthThroughGateway()
    {
        Skip.IfNot(_fixture.GatewayReady, "Gateway is not reachable at " + E2EEnvironment.ApiUrl);
        using var client = CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/todos")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/ai/knowledge/documents")).StatusCode);
    }

    [SkippableFact]
    public async Task TodosAndKnowledge_SucceedThroughGateway_WhenAuthenticated()
    {
        Skip.IfNot(_fixture.GatewayReady && _fixture.AppReady, "Aspire stack is not reachable.");
        Skip.IfNot(File.Exists(E2EEnvironment.StorageStateA), "Auth0 storageState is missing. Set E2E_AUTH0_USER and E2E_AUTH0_PASSWORD.");

        await using var browser = await _fixture.LaunchAsync();
        var page = await _fixture.NewPageAsync(browser, E2EEnvironment.StorageStateA);
        await page.GotoAsync(E2EEnvironment.BaseUrl + "/");
        await page.GetByTestId("dashboard-title").WaitForAsync();
        var token = await ReadAccessTokenAsync(page);
        Skip.If(string.IsNullOrWhiteSpace(token), "Could not read Auth0 access token from browser storage.");

        using var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/todos")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/ai/knowledge/documents")).StatusCode);
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };
        return new HttpClient(handler) { BaseAddress = new Uri(E2EEnvironment.ApiUrl + "/") };
    }

    private static async Task<string?> ReadAccessTokenAsync(IPage page)
    {
        return await page.EvaluateAsync<string?>(
            """
            () => {
              for (let i = 0; i < localStorage.length; i++) {
                const key = localStorage.key(i);
                if (!key) continue;
                const raw = localStorage.getItem(key);
                if (!raw || !raw.includes('access_token')) continue;
                try {
                  const parsed = JSON.parse(raw);
                  if (parsed?.body?.access_token) return parsed.body.access_token;
                  if (parsed?.access_token) return parsed.access_token;
                } catch { }
              }
              return null;
            }
            """);
    }
}
