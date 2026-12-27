using System.Net.Http.Json;
using System.Text.Json;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Fistix.TaskManager.ViewModel.Dtos;
using Fistix.TaskManager.ViewModel.Queries.Todos;

namespace Fistix.TaskManager.Integration.Tests.Infrastructure;

internal static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var payload = await response.Content.ReadFromJsonAsync<T>(Options);
        Assert.NotNull(payload);
        return payload!;
    }

    public static async Task<TodoTaskDto> CreateTodoAsync(HttpClient client, string title, string? description = null)
    {
        var response = await client.PostAsJsonAsync("/api/todos", new CreateTodoTaskCommand
        {
            Title = title,
            Description = description ?? $"{title} description",
            DueDate = DateTime.UtcNow.AddDays(4)
        });
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<TodoTaskDto>(response);
    }

    public static async Task<List<TodoTaskDto>> ListTodosAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/todos");
        response.EnsureSuccessStatusCode();
        var result = await ReadAsync<GetAllTodoTasksQueryResult>(response);
        return result.Payload ?? [];
    }
}
