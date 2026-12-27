using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.DataLayer.Repositories;
using Fistix.TaskManager.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace Fistix.TaskManager.Integration.Tests;

public sealed class DataLayerIntegrationTests : IntegrationTestBase
{
    public DataLayerIntegrationTests(PostgresFixture postgres) : base(postgres) { }

    private PostgresFixture _postgres => Postgres;

    [Fact]
    public async Task Migrations_CreateVectorExtensionAndSeedUsers()
    {
        await using var db = _postgres.CreateWriteContext();
        var extension = await db.Database
            .SqlQueryRaw<string>("SELECT extname AS \"Value\" FROM pg_extension WHERE extname = 'vector'")
            .SingleOrDefaultAsync();

        Assert.Equal("vector", extension);
        Assert.True(await db.UserProfiles.AnyAsync(u => u.EmailAddress == TestUsers.DevEmail));
        Assert.True(await db.UserProfiles.AnyAsync(u => u.EmailAddress == TestUsers.AdminEmail));
    }

    [Fact]
    public async Task GetByOwner_ReturnsOnlyOwnedTodos()
    {
        var ownedTitle = $"owned-{Guid.NewGuid():N}";
        var otherTitle = $"other-{Guid.NewGuid():N}";
        await SeedTodoAsync(TestUsers.DevExternalId, ownedTitle);
        await SeedTodoAsync(_postgres.OtherUserExternalId, otherTitle);

        await using var write = _postgres.CreateWriteContext();
        await using var read = _postgres.CreateReadContext();
        var repo = new TodoTaskRepository(write, read);
        var owned = await repo.GetByOwner(TestUsers.DevExternalId, CancellationToken.None);

        Assert.Contains(owned, t => t.Title == ownedTitle);
        Assert.DoesNotContain(owned, t => t.Title == otherTitle);
    }

    [Fact]
    public async Task TodoExternalId_IsUnique()
    {
        var first = await SeedTodoAsync(TestUsers.DevExternalId, $"unique-{Guid.NewGuid():N}");
        await using var db = _postgres.CreateWriteContext();
        var duplicate = NewTodo(TestUsers.DevExternalId, $"dup-{Guid.NewGuid():N}");
        typeof(Fistix.TaskManager.Core.DomainModel.SeedWork.Entity)
            .GetProperty(nameof(TodoTask.ExternalId))!
            .SetValue(duplicate, first.ExternalId);
        db.TodoTasks.Add(duplicate);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task VectorAndLexicalSearch_FindOwnedTodo()
    {
        var title = $"kubernetes rollout {Guid.NewGuid():N}";
        var todo = await SeedTodoAsync(TestUsers.DevExternalId, title, "Ship the cluster upgrade");
        var vector = StubEmbeddingService.VectorFor(title);
        await using var write = _postgres.CreateWriteContext();
        await using var read = _postgres.CreateReadContext();
        write.TodoEmbeddings.Add(new TodoEmbedding
        {
            TodoId = todo.Id,
            Embedding = new Vector(vector),
            EmbeddingModel = "bge-small-en-v1.5",
            CreatedAt = DateTime.UtcNow
        });
        await write.SaveChangesAsync();

        var vectors = new TodoEmbeddingRepository(write, read);
        var lexical = new TodoLexicalSearchRepository(read);
        var vectorHits = await vectors.SearchSimilarAsync(
            vector, "bge-small-en-v1.5", TestUsers.DevExternalId, 5, CancellationToken.None);
        var lexicalHits = await lexical.SearchAsync(
            "kubernetes", TestUsers.DevExternalId, 5, null, CancellationToken.None);

        Assert.Contains(vectorHits, h => h.TodoExternalId == todo.ExternalId);
        Assert.Contains(lexicalHits, h => h.TodoExternalId == todo.ExternalId);
    }

    [Fact]
    public async Task KnowledgeSearch_IsOwnerScoped()
    {
        var marker = $"handbook-{Guid.NewGuid():N}";
        var owned = await SeedKnowledgeAsync(TestUsers.DevExternalId, marker);
        var foreign = await SeedKnowledgeAsync(_postgres.OtherUserExternalId, marker);

        await using var write = _postgres.CreateWriteContext();
        await using var read = _postgres.CreateReadContext();
        var vectors = new KnowledgeChunkEmbeddingRepository(write, read);
        var lexical = new KnowledgeLexicalSearchRepository(read);
        var query = StubEmbeddingService.VectorFor(marker);

        var vectorHits = await vectors.SearchSimilarAsync(
            query, "bge-small-en-v1.5", TestUsers.DevExternalId, 5, CancellationToken.None);
        var lexicalHits = await lexical.SearchAsync(marker, TestUsers.DevExternalId, 5, CancellationToken.None);

        Assert.Contains(vectorHits, h => h.ChunkExternalId == owned.ChunkExternalId);
        Assert.DoesNotContain(vectorHits, h => h.ChunkExternalId == foreign.ChunkExternalId);
        Assert.Contains(lexicalHits, h => h.ChunkExternalId == owned.ChunkExternalId);
        Assert.DoesNotContain(lexicalHits, h => h.ChunkExternalId == foreign.ChunkExternalId);
    }

    private async Task<TodoTask> SeedTodoAsync(Guid ownerId, string title, string description = "details")
    {
        await using var db = _postgres.CreateWriteContext();
        var todo = NewTodo(ownerId, title, description);
        db.TodoTasks.Add(todo);
        await db.SaveChangesAsync();
        return todo;
    }

    private static TodoTask NewTodo(Guid ownerId, string title, string description = "details")
    {
        var todo = new TodoTask
        {
            Title = title,
            Description = description,
            DueDate = DateTime.UtcNow.AddDays(3),
            CreatedOn = DateTime.UtcNow,
            CreatedByUserId = ownerId,
            Status = "Pending",
            Priority = "Medium"
        };
        todo.GenerateNewExternalId();
        return todo;
    }

    private async Task<(Guid DocumentExternalId, Guid ChunkExternalId)> SeedKnowledgeAsync(Guid ownerId, string content)
    {
        await using var db = _postgres.CreateWriteContext();
        var document = new KnowledgeDocument
        {
            CreatedByUserId = ownerId,
            FileName = $"{content}.md",
            ContentType = "text/markdown",
            FileSizeBytes = content.Length,
            Status = "Ready",
            ExtractedText = content,
            ChunkCount = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        document.GenerateNewExternalId();
        var chunk = new KnowledgeChunk
        {
            Document = document,
            Ordinal = 0,
            Content = content,
            CreatedAt = DateTime.UtcNow
        };
        chunk.GenerateNewExternalId();
        db.KnowledgeDocuments.Add(document);
        db.KnowledgeChunks.Add(chunk);
        await db.SaveChangesAsync();

        db.KnowledgeChunkEmbeddings.Add(new KnowledgeChunkEmbedding
        {
            ChunkId = chunk.Id,
            Embedding = new Vector(StubEmbeddingService.VectorFor(content)),
            EmbeddingModel = "bge-small-en-v1.5",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return (document.ExternalId, chunk.ExternalId);
    }
}
