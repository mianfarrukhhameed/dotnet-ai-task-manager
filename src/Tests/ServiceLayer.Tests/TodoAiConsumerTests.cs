#nullable enable

using Fistix.TaskManager.AiLayer.Shared;
using Fistix.TaskManager.Contracts.Todos;
using Fistix.TaskManager.ServiceLayer.Messaging;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Dtos;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fistix.TaskManager.ServiceLayer.Tests;

public class TodoAiConsumerTests
{
    [Fact]
    public async Task Classify_Skips_WhenFeatureDisabled()
    {
        var processor = new FakeClassificationProcessor();
        var consumer = new ClassifyTodoConsumer(
            processor,
            new AiConfiguration { Features = { EnableClassification = false } },
            NullLogger<ClassifyTodoConsumer>.Instance);

        await consumer.Consume(new StubConsumeContext<TodoCreated>(new TodoCreated(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow)));

        Assert.Equal(0, processor.Calls);
    }

    [Fact]
    public async Task Classify_Runs_WhenFeatureEnabled()
    {
        var processor = new FakeClassificationProcessor();
        var id = Guid.NewGuid();
        var consumer = new ClassifyTodoConsumer(
            processor,
            new AiConfiguration { Features = { EnableClassification = true } },
            NullLogger<ClassifyTodoConsumer>.Instance);

        await consumer.Consume(new StubConsumeContext<TodoCreated>(new TodoCreated(id, Guid.NewGuid(), DateTime.UtcNow)));

        Assert.Equal(1, processor.Calls);
        Assert.Equal(id, processor.LastId);
    }

    [Fact]
    public async Task Classify_SkipsUpdated_WhenTextUnchanged()
    {
        var processor = new FakeClassificationProcessor();
        var consumer = new ClassifyTodoConsumer(
            processor,
            new AiConfiguration { Features = { EnableClassification = true } },
            NullLogger<ClassifyTodoConsumer>.Instance);

        await consumer.Consume(new StubConsumeContext<TodoUpdated>(
            new TodoUpdated(Guid.NewGuid(), Guid.NewGuid(), TextChanged: false, DateTime.UtcNow)));

        Assert.Equal(0, processor.Calls);
    }

    [Fact]
    public async Task Embed_Skips_WhenFeatureDisabled()
    {
        var processor = new FakeEmbeddingProcessor();
        var consumer = new EmbedTodoConsumer(
            processor,
            new AiConfiguration { Features = { EnableEmbeddings = false } },
            NullLogger<EmbedTodoConsumer>.Instance);

        await consumer.Consume(new StubConsumeContext<TodoCreated>(new TodoCreated(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow)));

        Assert.Equal(0, processor.Calls);
    }

    [Fact]
    public async Task Embed_Runs_WhenFeatureEnabled()
    {
        var processor = new FakeEmbeddingProcessor();
        var consumer = new EmbedTodoConsumer(
            processor,
            new AiConfiguration { Features = { EnableEmbeddings = true } },
            NullLogger<EmbedTodoConsumer>.Instance);

        await consumer.Consume(new StubConsumeContext<TodoCreated>(new TodoCreated(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow)));

        Assert.Equal(1, processor.Calls);
    }

    private sealed class FakeClassificationProcessor : IClassificationProcessor
    {
        public int Calls { get; private set; }
        public Guid LastId { get; private set; }

        public Task<TaskClassificationDto> ProcessAsync(Guid todoExternalId, bool force, CancellationToken cancellationToken)
            => ProcessQueuedAsync(todoExternalId, cancellationToken);

        public Task<TaskClassificationDto> ProcessQueuedAsync(Guid todoExternalId, CancellationToken cancellationToken)
        {
            Calls++;
            LastId = todoExternalId;
            return Task.FromResult(new TaskClassificationDto { TodoExternalId = todoExternalId });
        }
    }

    private sealed class FakeEmbeddingProcessor : IEmbeddingProcessor
    {
        public int Calls { get; private set; }

        public Task ProcessQueuedAsync(Guid todoExternalId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task BackfillMissingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubConsumeContext<T>(T message) : ConsumeContext<T> where T : class
    {
        public T Message { get; } = message;
        public CancellationToken CancellationToken => CancellationToken.None;
        public ReceiveContext ReceiveContext => throw new NotImplementedException();
        public SerializerContext SerializerContext => throw new NotImplementedException();
        public Task ConsumeCompleted => Task.CompletedTask;
        public IEnumerable<string> SupportedMessageTypes => [];
        public Guid? MessageId => Guid.NewGuid();
        public Guid? RequestId => null;
        public Guid? CorrelationId => null;
        public Guid? ConversationId => null;
        public Guid? InitiatorId => null;
        public DateTime? ExpirationTime => null;
        public Uri? SourceAddress => null;
        public Uri? DestinationAddress => null;
        public Uri? ResponseAddress => null;
        public Uri? FaultAddress => null;
        public DateTime? SentTime => DateTime.UtcNow;
        public Headers Headers => throw new NotImplementedException();
        public HostInfo Host => throw new NotImplementedException();
        public Task NotifyConsumed(TimeSpan duration, string consumerType) => Task.CompletedTask;
        public Task NotifyFaulted(TimeSpan duration, string consumerType, Exception exception) => Task.CompletedTask;
        public Task NotifyConsumed<T1>(ConsumeContext<T1> context, TimeSpan duration, string consumerType) where T1 : class => Task.CompletedTask;
        public Task NotifyFaulted<T1>(ConsumeContext<T1> context, TimeSpan duration, string consumerType, Exception exception) where T1 : class => Task.CompletedTask;
        public bool HasMessageType(Type messageType) => messageType == typeof(T);
        public bool TryGetMessage<T1>(out ConsumeContext<T1> consumeContext) where T1 : class { consumeContext = null!; return false; }
        public void AddConsumeTask(Task task) { }
        public Task RespondAsync<T1>(T1 message) where T1 : class => Task.CompletedTask;
        public Task RespondAsync<T1>(T1 message, IPipe<SendContext<T1>> sendPipe) where T1 : class => Task.CompletedTask;
        public Task RespondAsync<T1>(T1 message, IPipe<SendContext> sendPipe) where T1 : class => Task.CompletedTask;
        public Task RespondAsync(object message) => Task.CompletedTask;
        public Task RespondAsync(object message, Type messageType) => Task.CompletedTask;
        public Task RespondAsync(object message, IPipe<SendContext> sendPipe) => Task.CompletedTask;
        public Task RespondAsync(object message, Type messageType, IPipe<SendContext> sendPipe) => Task.CompletedTask;
        public Task RespondAsync<T1>(object values) where T1 : class => Task.CompletedTask;
        public Task RespondAsync<T1>(object values, IPipe<SendContext<T1>> sendPipe) where T1 : class => Task.CompletedTask;
        public Task RespondAsync<T1>(object values, IPipe<SendContext> sendPipe) where T1 : class => Task.CompletedTask;
        public void Respond<T1>(T1 message) where T1 : class { }
        public bool HasPayloadType(Type payloadType) => false;
        public bool TryGetPayload<T1>(out T1 payload) where T1 : class { payload = null!; return false; }
        public T1 GetOrAddPayload<T1>(PayloadFactory<T1> payloadFactory) where T1 : class => payloadFactory();
        public T1 AddOrUpdatePayload<T1>(PayloadFactory<T1> addFactory, UpdatePayloadFactory<T1> updateFactory) where T1 : class => addFactory();
        public Task Publish<T1>(T1 message, CancellationToken cancellationToken = default) where T1 : class => Task.CompletedTask;
        public Task Publish<T1>(T1 message, IPipe<PublishContext<T1>> publishPipe, CancellationToken cancellationToken = default) where T1 : class => Task.CompletedTask;
        public Task Publish<T1>(T1 message, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default) where T1 : class => Task.CompletedTask;
        public Task Publish(object message, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish(object message, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish(object message, Type messageType, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish(object message, Type messageType, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<T1>(object values, CancellationToken cancellationToken = default) where T1 : class => Task.CompletedTask;
        public Task Publish<T1>(object values, IPipe<PublishContext<T1>> publishPipe, CancellationToken cancellationToken = default) where T1 : class => Task.CompletedTask;
        public Task Publish<T1>(object values, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default) where T1 : class => Task.CompletedTask;
        public ConnectHandle ConnectPublishObserver(IPublishObserver observer) => throw new NotImplementedException();
        public ConnectHandle ConnectSendObserver(ISendObserver observer) => throw new NotImplementedException();
        public Task<ISendEndpoint> GetSendEndpoint(Uri address) => throw new NotImplementedException();
    }
}
