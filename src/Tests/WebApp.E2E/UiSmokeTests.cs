using System.Text;
using Microsoft.Playwright;
using Xunit;

namespace Fistix.TaskManager.WebApp.E2E;

[Collection(PlaywrightCollection.Name)]
public sealed class UiSmokeTests
{
    private readonly PlaywrightFixture _fixture;

    public UiSmokeTests(PlaywrightFixture fixture) => _fixture = fixture;

    [SkippableFact]
    public async Task AnonymousTodo_RedirectsToLogin()
    {
        Skip.IfNot(_fixture.AppReady, "WebApp is not reachable at " + E2EEnvironment.BaseUrl);
        await using var browser = await _fixture.LaunchAsync();
        var page = await _fixture.NewPageAsync(browser);
        await page.GotoAsync(E2EEnvironment.BaseUrl + "/todo");
        await page.WaitForURLAsync(
            url => url.Contains("authentication/login", StringComparison.OrdinalIgnoreCase)
                   || url.Contains("auth0.com", StringComparison.OrdinalIgnoreCase),
            new() { Timeout = 30000 });
    }

    [SkippableFact]
    public async Task DashboardNav_ReachesMainPages()
    {
        var page = await OpenAuthenticatedAsync();
        await page.GetByTestId("nav-todos").ClickAsync();
        await page.GetByTestId("todo-page").WaitForAsync();
        await page.GetByTestId("nav-sprints").ClickAsync();
        await page.GetByTestId("sprints-page").WaitForAsync();
        await page.GetByTestId("nav-ai-chat").ClickAsync();
        await page.GetByTestId("ai-chat-page").WaitForAsync();
        await page.GetByTestId("nav-knowledge-lab").ClickAsync();
        await page.GetByTestId("knowledge-page").WaitForAsync();
        await page.GetByTestId("nav-ai-import").ClickAsync();
        await page.GetByTestId("ai-import-page").WaitForAsync();
        await page.GetByTestId("nav-dashboard").ClickAsync();
        await page.GetByTestId("dashboard-title").WaitForAsync();
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task CreateEditAndListTodo()
    {
        var page = await OpenAuthenticatedAsync();
        var title = $"e2e-{Guid.NewGuid():N}";
        await page.GetByTestId("nav-todos").ClickAsync();
        await FillMudAsync(page, "todo-create-title", title);
        await FillMudAsync(page, "todo-create-description", "created by playwright");
        await page.GetByTestId("todo-create-submit").ClickAsync();
        await page.GetByTestId("todo-grid").GetByText(title).WaitForAsync();

        await page.GetByTestId("todo-grid").Locator("tr", new() { HasText = title }).GetByTestId("todo-details").ClickAsync();
        await page.GetByTestId("todo-edit").ClickAsync();
        var edited = title + "-edited";
        await FillMudAsync(page, "todo-edit-title", edited);
        await page.GetByTestId("todo-edit-save").ClickAsync();
        await page.GetByTestId("todo-grid").GetByText(edited).WaitForAsync();
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task SemanticSearchToggle_RunsSearch()
    {
        var page = await OpenAuthenticatedAsync();
        await page.GetByTestId("nav-todos").ClickAsync();
        await page.GetByTestId("todo-semantic-toggle").ClickAsync();
        await FillMudAsync(page, "todo-search", "planning");
        await page.GetByTestId("todo-search-submit").ClickAsync();
        await page.GetByTestId("todo-grid").WaitForAsync();
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task Details_SummarizeAndApplyClassification()
    {
        var page = await OpenAuthenticatedAsync();
        var title = $"e2e-ai-{Guid.NewGuid():N}";
        await CreateTodoAsync(page, title);
        await page.GetByTestId("todo-grid").Locator("tr", new() { HasText = title }).GetByTestId("todo-details").ClickAsync();
        await page.GetByTestId("todo-details-panel").WaitForAsync();

        var summarize = page.GetByTestId("todo-summarize");
        if (await summarize.CountAsync() > 0)
        {
            await summarize.ClickAsync();
        }

        await page.GetByTestId("todo-summary").WaitForAsync(new() { Timeout = 45000 });

        var classify = page.GetByTestId("todo-classify");
        if (await classify.CountAsync() > 0)
        {
            await classify.ClickAsync();
        }

        var apply = page.GetByTestId("todo-apply-priority");
        await apply.WaitForAsync(new() { Timeout = 45000 });
        await apply.ClickAsync();
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task AiChat_Ask_ReturnsAnswer()
    {
        var page = await OpenAuthenticatedAsync();
        await page.GetByTestId("nav-ai-chat").ClickAsync();
        await FillMudAsync(page, "ai-chat-question", "What tasks are due this week?");
        await page.GetByTestId("ai-chat-ask").ClickAsync();
        await page.GetByTestId("ai-chat-answer").WaitForAsync(new() { Timeout = 45000 });
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task AiChat_ToolsConfirm_CreatesTodo()
    {
        var page = await OpenAuthenticatedAsync();
        await page.GetByTestId("nav-ai-chat").ClickAsync();
        await page.GetByRole(AriaRole.Tab, new() { Name = "Function calling" }).ClickAsync();
        await FillMudAsync(page, "ai-chat-tools-prompt", "Create a planning task");
        await page.GetByTestId("ai-chat-propose").ClickAsync();
        await page.GetByTestId("ai-chat-tools-confirm").WaitForAsync(new() { Timeout = 45000 });
        await page.GetByTestId("ai-chat-tools-confirm").ClickAsync();
        await page.GetByText("Execution results").WaitForAsync(new() { Timeout = 30000 });
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task SprintOptimize_Approve_ShowsSprintDetail()
    {
        var page = await OpenAuthenticatedAsync();
        await CreateTodoAsync(page, $"e2e-sprint-{Guid.NewGuid():N}");
        await page.GetByTestId("nav-ai-chat").ClickAsync();
        await page.GetByRole(AriaRole.Tab, new() { Name = "Optimize Sprint" }).ClickAsync();
        await page.GetByTestId("ai-chat-optimize-sprint").ClickAsync();
        await page.GetByTestId("ai-chat-approve-sprint").WaitForAsync(new() { Timeout = 90000 });
        await page.GetByTestId("ai-chat-approve-sprint").ClickAsync();
        await page.GetByTestId("nav-sprints").ClickAsync();
        await page.GetByTestId("sprints-grid").WaitForAsync(new() { Timeout = 30000 });
        await page.GetByTestId("sprints-grid").GetByRole(AriaRole.Link, new() { Name = "View" }).First.ClickAsync();
        await page.GetByTestId("sprint-detail").WaitForAsync();
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task KnowledgeLab_UploadAndAsk()
    {
        var page = await OpenAuthenticatedAsync();
        await page.GetByTestId("nav-knowledge-lab").ClickAsync();
        var marker = $"kb-{Guid.NewGuid():N}";
        var path = Path.Combine(Path.GetTempPath(), marker + ".md");
        await File.WriteAllTextAsync(path, $"# Notes\n\nRestart {marker} after deploy.");
        await page.GetByTestId("knowledge-upload").Locator("input[type=file]").SetInputFilesAsync(path);
        await page.GetByTestId("knowledge-index").ClickAsync();
        await page.GetByText("Ready").WaitForAsync(new() { Timeout = 60000 });
        await FillMudAsync(page, "knowledge-question", $"How do I restart {marker}?");
        await page.GetByTestId("knowledge-ask").ClickAsync();
        await page.GetByTestId("knowledge-answer").WaitForAsync(new() { Timeout = 45000 });
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task CsvImport_AndBatchProgress()
    {
        var page = await OpenAuthenticatedAsync();
        await page.GetByTestId("nav-ai-import").ClickAsync();
        var path = Path.Combine(Path.GetTempPath(), $"e2e-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(path, "Title,Description,DueDate,Priority\nE2E import,from csv,2030-01-15,Medium\n", Encoding.UTF8);
        await page.GetByTestId("ai-import-upload").Locator("input[type=file]").SetInputFilesAsync(path);
        await page.GetByTestId("ai-import-submit").ClickAsync();
        await page.GetByText("imported").WaitForAsync(new() { Timeout = 30000 });
        await page.GetByTestId("ai-import-start-batch").ClickAsync();
        await page.GetByTestId("ai-import-batch-status").WaitForAsync(new() { Timeout = 45000 });
        await page.Context.CloseAsync();
    }

    [SkippableFact]
    public async Task UserB_CannotSeeUserATodos()
    {
        Skip.IfNot(E2EEnvironment.HasUserB, "Set E2E_AUTH0_USER_B and E2E_AUTH0_PASSWORD_B for isolation.");
        Skip.IfNot(File.Exists(E2EEnvironment.StorageStateB), "User B storageState is missing.");

        var title = $"e2e-private-{Guid.NewGuid():N}";
        var pageA = await OpenAuthenticatedAsync();
        await CreateTodoAsync(pageA, title);
        await pageA.Context.CloseAsync();

        await using var browser = await _fixture.LaunchAsync();
        var pageB = await _fixture.NewPageAsync(browser, E2EEnvironment.StorageStateB);
        await pageB.GotoAsync(E2EEnvironment.BaseUrl + "/todo");
        await pageB.GetByTestId("todo-page").WaitForAsync();
        Assert.Equal(0, await pageB.GetByTestId("todo-grid").GetByText(title).CountAsync());
        await pageB.Context.CloseAsync();
    }

    [SkippableFact]
    [Trait("Category", "Voice")]
    public async Task VoiceDictate_UsesStubbedMediaRecorder()
    {
        Skip.IfNot(string.Equals(Environment.GetEnvironmentVariable("E2E_VOICE"), "1", StringComparison.Ordinal),
            "Set E2E_VOICE=1 to run the stubbed voice smoke.");
        var page = await OpenAuthenticatedAsync();
        await page.AddInitScriptAsync(
            """
            (() => {
              const blob = new Blob([new Uint8Array([1,2,3,4])], { type: 'audio/webm' });
              class FakeRecorder {
                constructor() { this.state = 'inactive'; this.ondataavailable = null; this.onstop = null; }
                start() { this.state = 'recording'; }
                stop() {
                  this.state = 'inactive';
                  this.ondataavailable && this.ondataavailable({ data: blob });
                  this.onstop && this.onstop();
                }
              }
              FakeRecorder.isTypeSupported = () => true;
              window.MediaRecorder = FakeRecorder;
              navigator.mediaDevices.getUserMedia = async () => new MediaStream();
            })();
            """);
        await page.GotoAsync(E2EEnvironment.BaseUrl + "/todo");
        await page.GetByTestId("voice-dictate").WaitForAsync();
        await page.Context.CloseAsync();
    }

    private async Task<IPage> OpenAuthenticatedAsync()
    {
        Skip.IfNot(_fixture.AppReady, "WebApp is not reachable at " + E2EEnvironment.BaseUrl);
        Skip.IfNot(E2EEnvironment.HasUserA, "Set E2E_AUTH0_USER and E2E_AUTH0_PASSWORD.");
        Skip.IfNot(File.Exists(E2EEnvironment.StorageStateA), "Auth0 storageState was not created.");
        var browser = await _fixture.LaunchAsync();
        var page = await _fixture.NewPageAsync(browser, E2EEnvironment.StorageStateA);
        await page.GotoAsync(E2EEnvironment.BaseUrl + "/");
        await page.GetByTestId("dashboard-title").WaitForAsync(new() { Timeout = 30000 });
        return page;
    }

    private static async Task CreateTodoAsync(IPage page, string title)
    {
        await page.GetByTestId("nav-todos").ClickAsync();
        await FillMudAsync(page, "todo-create-title", title);
        await FillMudAsync(page, "todo-create-description", title + " description");
        await page.GetByTestId("todo-create-submit").ClickAsync();
        await page.GetByTestId("todo-grid").GetByText(title).WaitForAsync();
    }

    private static async Task FillMudAsync(IPage page, string testId, string value)
    {
        var field = page.GetByTestId(testId);
        var input = field.Locator("input, textarea").First;
        if (await input.CountAsync() == 0)
        {
            input = field;
        }

        await input.FillAsync(value);
    }
}
