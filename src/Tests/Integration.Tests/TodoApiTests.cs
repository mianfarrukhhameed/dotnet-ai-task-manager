using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.Integration.Tests.Infrastructure;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Fistix.TaskManager.ViewModel.Dtos;
using Microsoft.EntityFrameworkCore;

namespace Fistix.TaskManager.Integration.Tests;

public sealed class TodoApiTests : IntegrationTestBase
{
    public TodoApiTests(PostgresFixture postgres) : base(postgres) { }

    private PostgresFixture _postgres => Postgres;

    [Fact]
    public async Task Todos_RequireAuthentication()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient(token: "");
        var response = await client.GetAsync("/api/todos");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateListAndUpdate_Todo()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(client, $"api-create-{Guid.NewGuid():N}");

        var listed = await ApiJson.ListTodosAsync(client);
        Assert.Contains(listed, t => t.ExternalId == created.ExternalId);

        var update = await client.PutAsJsonAsync($"/api/todos/{created.ExternalId}", new UpdateTodoTaskCommand
        {
            ExternalId = created.ExternalId,
            Title = created.Title + " updated",
            Description = created.Description ?? "updated",
            DueDate = created.DueDate ?? DateTime.UtcNow.AddDays(5),
            Priority = "High"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await ApiJson.ReadAsync<TodoTaskDto>(update);
        Assert.Equal("High", updated.Priority);
    }

    [Fact]
    public async Task OtherUser_CannotUpdateForeignTodo()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var owner = factory.CreateAuthenticatedClient("dev");
        using var other = factory.CreateAuthenticatedClient("other");
        var created = await ApiJson.CreateTodoAsync(owner, $"owned-{Guid.NewGuid():N}");

        var response = await other.PutAsJsonAsync($"/api/todos/{created.ExternalId}", new UpdateTodoTaskCommand
        {
            ExternalId = created.ExternalId,
            Title = "hijack",
            Description = "nope",
            DueDate = DateTime.UtcNow.AddDays(2),
            Priority = "Low"
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CsvImportAndDelete_RoundTrip()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var tag = $"csv-{Guid.NewGuid():N}"[..12];
        var csv = $"Title,Description,DueDate,Priority{Environment.NewLine}Imported task,From csv,{DateTime.UtcNow.AddDays(6):yyyy-MM-dd},Medium{Environment.NewLine}";

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "todos.csv");
        form.Add(new StringContent(tag), "importTag");

        var import = await client.PostAsync("/api/todos/import/csv", form);
        Assert.Equal(HttpStatusCode.OK, import.StatusCode);
        var imported = await ApiJson.ReadAsync<TodoCsvImportResultDto>(import);
        Assert.Equal(1, imported.ImportedCount);

        var listed = await ApiJson.ListTodosAsync(client);
        Assert.Contains(listed, t => imported.TodoExternalIds.Contains(t.ExternalId));

        var delete = await client.DeleteAsync($"/api/todos/import/{tag}");
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        var deleted = await ApiJson.ReadAsync<DeleteImportedTodosResultDto>(delete);
        Assert.Equal(1, deleted.DeletedCount);
    }

    [Fact]
    public async Task CreateTodo_CommitsMetadataWithRow()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(client, $"outbox-{Guid.NewGuid():N}");

        await using var db = _postgres.CreateWriteContext();
        var todo = await db.TodoTasks.Include(t => t.AiMetadata)
            .SingleAsync(t => t.ExternalId == created.ExternalId);
        Assert.NotNull(todo.AiMetadata);
        Assert.Equal(ClassificationStatus.Pending, todo.AiMetadata!.ClassificationStatus);
    }
}
