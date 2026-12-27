using Fistix.TaskManager.AiLayer.Abstractions;
using Fistix.TaskManager.AiLayer.Shared;
using Fistix.TaskManager.Core.Config;
using Fistix.TaskManager.DataLayer;
using Fistix.TaskManager.ServiceLayer;
using Fistix.TaskManager.ServiceLayer.Messaging;
using Fistix.TaskManager.ServiceLayer.Notifications;
using Fistix.TaskManager.ServiceLayer.Todos;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Fistix.TaskManager.Integration.Tests.Infrastructure;

public sealed class AiWorkerTestHost : IAsyncDisposable
{
    private readonly IHost _host;

    private AiWorkerTestHost(IHost host) => _host = host;

    public static async Task<AiWorkerTestHost> StartAsync(PostgresFixture fixture)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = "Testing"
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MainDb"] = fixture.ConnectionString,
            ["ConnectionStrings:MainDbRead"] = fixture.ConnectionString,
            ["ConnectionStrings:rabbitmq"] = fixture.RabbitMqConnectionString,
            ["Ai:Features:EnableClassification"] = "true",
            ["Ai:Features:EnableEmbeddings"] = "true",
            ["Ai:Embedding:Provider"] = "Onnx",
            ["MassTransit:EndpointPrefix"] = TestBusScope.CurrentPrefix
        });

        var masterConfig = new MasterConfig
        {
            ConnectionString = builder.Configuration.GetSection("ConnectionStrings").Get<ConnectionStringConfig>()
                ?? new ConnectionStringConfig()
        };

        builder.Services.AddServiceLayer(masterConfig, ServiceLayerHostOptions.None);
        builder.Services.RemoveAll<IClassificationNotifier>();
        builder.Services.AddScoped<IClassificationNotifier, BusClassificationNotifier>();
        builder.Services.AddSingleton(_ =>
        {
            var aiConfig = new AiConfiguration();
            builder.Configuration.GetSection("Ai").Bind(aiConfig);
            return aiConfig;
        });
        builder.Services.RemoveAll<IEmbeddingService>();
        builder.Services.AddSingleton<IEmbeddingService, StubEmbeddingService>();
        builder.Services.RemoveAll<IClassificationProcessor>();
        builder.Services.AddScoped<IClassificationProcessor, StubClassificationProcessor>();

        builder.Services.AddMassTransit(x =>
        {
            x.AddConsumer<ClassifyTodoConsumer>();
            x.AddConsumer<EmbedTodoConsumer>();
            x.AddEntityFrameworkOutbox<WriteEfContext>(o =>
            {
                o.QueryDelay = TimeSpan.FromSeconds(1);
                o.UsePostgres();
            });
            x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(TestBusScope.CurrentPrefix, includeNamespace: false));
            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(fixture.RabbitMqConnectionString);
                cfg.ConfigureEndpoints(context);
            });
        });

        var host = builder.Build();
        await host.StartAsync();
        return new AiWorkerTestHost(host);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
    }
}
