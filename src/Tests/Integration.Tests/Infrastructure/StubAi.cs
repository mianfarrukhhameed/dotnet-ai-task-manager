using Fistix.TaskManager.AiLayer.Abstractions;
using Fistix.TaskManager.Core.Abstractions.Repositories;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Dtos;

namespace Fistix.TaskManager.Integration.Tests.Infrastructure;

public sealed class StubLlmProvider : ILlmProviderService
{
    public Task<string> GetCompletionAsync(string prompt, CancellationToken cancellationToken = default)
    {
        if (prompt.Contains("function-calling", StringComparison.OrdinalIgnoreCase)
            || prompt.Contains("propose zero or more tool calls", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(
                """{"explanation":"create","calls":[{"toolName":"create_todo","arguments":{"title":"Plan sprint","description":"Draft plan"}}]}""");
        }

        if (prompt.Contains("Rewrite the user question", StringComparison.OrdinalIgnoreCase))
        {
            var idx = prompt.LastIndexOf("Question:", StringComparison.Ordinal);
            var question = idx >= 0 ? prompt[(idx + "Question:".Length)..].Trim() : "search";
            return Task.FromResult(question);
        }

        return Task.FromResult("Stub grounded answer from retrieved context.");
    }
}

public sealed class StubEmbeddingService : IEmbeddingService
{
    public string ModelName => "bge-small-en-v1.5";
    public int Dimension => 384;

    public Task<float[]> GenerateEmbeddingAsync(
        string text,
        EmbeddingInputKind kind = EmbeddingInputKind.Passage,
        CancellationToken cancellationToken = default)
        => Task.FromResult(VectorFor(text));

    public static float[] VectorFor(string text)
    {
        var vector = new float[384];
        var seed = text.GetHashCode(StringComparison.Ordinal);
        for (var i = 0; i < vector.Length; i++)
        {
            seed = unchecked(seed * 16777619) ^ (i + 1);
            vector[i] = ((seed & 0xFFFF) / 65535f) - 0.5f;
        }

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm > 0)
        {
            for (var i = 0; i < vector.Length; i++)
            {
                vector[i] /= norm;
            }
        }

        return vector;
    }
}

public sealed class StubSpeechToTextService : ISpeechToTextService
{
    public Task<string> TranscribeAsync(
        Stream audioStream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default)
        => Task.FromResult("create a planning task");
}

public sealed class ReadySpeechWarmup : ISpeechToTextModelWarmup
{
    public bool IsReady => true;
    public bool IsWarmingUp => false;
    public string? LastError => null;
    public void EnsureModelInBackground()
    {
    }
}

public sealed class StubClassificationProcessor : IClassificationProcessor
{
    private readonly ITodoTaskRepository _todos;
    private readonly ITodoAiMetadataRepository _metadata;

    public StubClassificationProcessor(ITodoTaskRepository todos, ITodoAiMetadataRepository metadata)
    {
        _todos = todos;
        _metadata = metadata;
    }

    public Task<TaskClassificationDto> ProcessAsync(Guid todoExternalId, bool force, CancellationToken cancellationToken)
        => PersistAsync(todoExternalId, cancellationToken);

    public Task<TaskClassificationDto> ProcessQueuedAsync(Guid todoExternalId, CancellationToken cancellationToken)
        => PersistAsync(todoExternalId, cancellationToken);

    private async Task<TaskClassificationDto> PersistAsync(Guid todoExternalId, CancellationToken cancellationToken)
    {
        var todo = await _todos.Get(todoExternalId, cancellationToken);
        await _metadata.UpsertClassificationAsync(
            todo.Id,
            "High",
            0.91f,
            "Stub classification",
            "stub",
            cancellationToken);

        return new TaskClassificationDto
        {
            TodoExternalId = todoExternalId,
            Status = ClassificationStatus.Completed,
            SuggestedPriority = "High",
            Confidence = 0.91f,
            Reason = "Stub classification",
            Model = "stub",
            GeneratedAt = DateTime.UtcNow
        };
    }
}
