extern alias TodoServiceHost;
extern alias KnowledgeServiceHost;
extern alias AiJobsServiceHost;
extern alias NotificationServiceHost;
extern alias WebApiHost;

using Fistix.TaskManager.AiLayer.Abstractions;
using Fistix.TaskManager.ServiceLayer.Todos;
using MassTransit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Fistix.TaskManager.Integration.Tests.Infrastructure;

public static class TestHostConfig
{
    public static void ApplyCommonSettings(IWebHostBuilder builder, PostgresFixture fixture, IDictionary<string, string?>? extra = null)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:MainDb", fixture.ConnectionString);
        builder.UseSetting("ConnectionStrings:MainDbRead", fixture.ConnectionString);
        builder.UseSetting("ConnectionStrings:rabbitmq", fixture.RabbitMqConnectionString);
        builder.UseSetting("ConnectionStrings:RabbitMQ", fixture.RabbitMqConnectionString);
        builder.UseSetting("Ai:Embedding:Provider", "Onnx");
        builder.UseSetting("Ai:Features:EnableSprintApproveSaga", "false");
        builder.UseSetting("Ai:Features:SemanticSearch:MinSimilarity", "-1");
        builder.UseSetting("Ai:Features:KnowledgeRag:MinSimilarity", "-1");
        builder.UseSetting("MassTransit:EndpointPrefix", TestBusScope.CurrentPrefix);
        foreach (var key in new[]
                 {
                     "SummarizeRateLimit", "ClassifyRateLimit", "SemanticSearchRateLimit", "RagRateLimit",
                     "KnowledgeRagRateLimit", "FunctionCallingRateLimit", "AgentsRateLimit", "VoiceTranscriptionRateLimit"
                 })
        {
            builder.UseSetting($"Ai:Features:{key}:Enabled", "false");
        }

        if (extra is null)
        {
            return;
        }

        foreach (var pair in extra)
        {
            builder.UseSetting(pair.Key, pair.Value);
        }
    }

    public static void ReplaceAuthAndAi(IServiceCollection services)
    {
        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                options.DefaultScheme = TestAuthHandler.SchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

        services.PostConfigure<AuthenticationOptions>(options =>
        {
            options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
            options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            options.DefaultScheme = TestAuthHandler.SchemeName;
        });

        services.RemoveAll<ILlmProviderService>();
        services.AddSingleton<ILlmProviderService, StubLlmProvider>();
        services.RemoveAll<IEmbeddingService>();
        services.AddSingleton<IEmbeddingService, StubEmbeddingService>();
        services.RemoveAll<ISpeechToTextService>();
        services.AddSingleton<ISpeechToTextService, StubSpeechToTextService>();
        services.RemoveAll<ISpeechToTextModelWarmup>();
        services.AddSingleton<ISpeechToTextModelWarmup, ReadySpeechWarmup>();
        services.RemoveAll<IClassificationProcessor>();
        services.AddScoped<IClassificationProcessor, StubClassificationProcessor>();
    }

    public static void ReplaceAuthOnly(IServiceCollection services)
    {
        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                options.DefaultScheme = TestAuthHandler.SchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

        services.PostConfigure<AuthenticationOptions>(options =>
        {
            options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
            options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            options.DefaultScheme = TestAuthHandler.SchemeName;
        });
    }
}

public abstract class TestApiFactory<TProgram> : WebApplicationFactory<TProgram>
    where TProgram : class
{
    public override async ValueTask DisposeAsync()
    {
        await StopBusAsync();
        await base.DisposeAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopBusAsync().GetAwaiter().GetResult();
        }

        base.Dispose(disposing);
    }

    private async Task StopBusAsync()
    {
        try
        {
            if (Services.GetService<IBusControl>() is not { } bus)
            {
                return;
            }

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            // HTTP can return before MassTransit finishes connecting. Stopping a bus that
            // is still starting leaves consumers attached to a disposed service provider.
            await bus.StartAsync(cts.Token);
            await bus.StopAsync(cts.Token);
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }
}

public sealed class TodoApiFactory : TestApiFactory<TodoServiceHost::Program>
{
    private readonly PostgresFixture _fixture;
    private readonly IDictionary<string, string?>? _extra;

    public TodoApiFactory(PostgresFixture fixture, IDictionary<string, string?>? extra = null)
    {
        _fixture = fixture;
        _extra = extra;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        TestHostConfig.ApplyCommonSettings(builder, _fixture, _extra);
        builder.ConfigureTestServices(TestHostConfig.ReplaceAuthAndAi);
    }

    public HttpClient CreateAuthenticatedClient(string token = "dev") => TestHttp.CreateClient(this, token);
}

public sealed class KnowledgeApiFactory : TestApiFactory<KnowledgeServiceHost::Program>
{
    private readonly PostgresFixture _fixture;

    public KnowledgeApiFactory(PostgresFixture fixture) => _fixture = fixture;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        TestHostConfig.ApplyCommonSettings(builder, _fixture);
        builder.ConfigureTestServices(TestHostConfig.ReplaceAuthAndAi);
    }

    public HttpClient CreateAuthenticatedClient(string token = "dev") => TestHttp.CreateClient(this, token);
}

public sealed class AiJobsApiFactory : TestApiFactory<AiJobsServiceHost::Program>
{
    private readonly PostgresFixture _fixture;
    private readonly IDictionary<string, string?>? _extra;

    public AiJobsApiFactory(PostgresFixture fixture, IDictionary<string, string?>? extra = null)
    {
        _fixture = fixture;
        _extra = extra;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        TestHostConfig.ApplyCommonSettings(builder, _fixture, _extra);
        builder.ConfigureTestServices(TestHostConfig.ReplaceAuthAndAi);
    }

    public HttpClient CreateAuthenticatedClient(string token = "dev") => TestHttp.CreateClient(this, token);
}

public sealed class NotificationApiFactory : TestApiFactory<NotificationServiceHost::Program>
{
    private readonly PostgresFixture _fixture;

    public NotificationApiFactory(PostgresFixture fixture) => _fixture = fixture;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        TestHostConfig.ApplyCommonSettings(builder, _fixture);
        builder.ConfigureTestServices(TestHostConfig.ReplaceAuthOnly);
    }
}

public sealed class WebApiFactory : TestApiFactory<WebApiHost::Program>
{
    private readonly PostgresFixture _fixture;

    public WebApiFactory(PostgresFixture fixture) => _fixture = fixture;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        TestHostConfig.ApplyCommonSettings(builder, _fixture);
        builder.ConfigureTestServices(services =>
        {
            TestHostConfig.ReplaceAuthAndAi(services);
            foreach (var descriptor in services.Where(d =>
                         d.ImplementationType == typeof(WebApiHost::Fistix.TaskManager.WebApi.Services.SpeechToTextWarmupHostedService)).ToList())
            {
                services.Remove(descriptor);
            }
        });
    }
}

public static class TestHttp
{
    public static HttpClient CreateClient<TEntryPoint>(TestApiFactory<TEntryPoint> factory, string token = "dev")
        where TEntryPoint : class
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        factory.Services.GetService<IBusControl>()?.StartAsync().GetAwaiter().GetResult();
        if (!string.IsNullOrEmpty(token))
        {
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }
}
