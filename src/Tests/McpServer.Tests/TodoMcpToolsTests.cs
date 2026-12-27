using Fistix.TaskManager.McpServer.Api;
using Fistix.TaskManager.McpServer.Auth;
using Fistix.TaskManager.McpServer.Configuration;
using Fistix.TaskManager.McpServer.Tools;
using Xunit;

namespace Fistix.TaskManager.McpServer.Tests;

public class TodoMcpToolsTests
{
    [Fact]
    public async Task CreateTodo_RequiresTitle()
    {
        var tools = CreateTools();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            tools.CreateTodo("  ", "desc", "High", "2026-07-20", CancellationToken.None));
        Assert.Equal("title", ex.ParamName);
    }

    [Fact]
    public async Task CreateTodo_RequiresValidDueDate()
    {
        var tools = CreateTools();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            tools.CreateTodo("Title", "desc", "High", "not-a-date", CancellationToken.None));
        Assert.Equal("dueDate", ex.ParamName);
    }

    [Fact]
    public async Task UpdateTodo_RequiresGuid()
    {
        var tools = CreateTools();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            tools.UpdateTodo("nope", "Title", null, null, null, CancellationToken.None));
        Assert.Equal("externalId", ex.ParamName);
    }

    [Fact]
    public async Task SearchTodos_RequiresQuery()
    {
        var tools = CreateTools();
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            tools.SearchTodos(" ", CancellationToken.None));
        Assert.Equal("query", ex.ParamName);
    }

    private static TodoMcpTools CreateTools()
    {
        var http = new HttpClient(new HttpClientHandler());
        var options = new McpServerOptions { ApiUrl = "https://localhost:5001" };
        var client = new TaskManagerApiClient(http, options, new StaticAccessTokenProvider("token"));
        return new TodoMcpTools(client);
    }
}
