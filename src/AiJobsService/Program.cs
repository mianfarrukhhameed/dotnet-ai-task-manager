using Fistix.TaskManager.AiJobsService.Sagas;
using Fistix.TaskManager.ApiHost.Shared.Extensions;
using Fistix.TaskManager.DataLayer;
using Fistix.TaskManager.DataLayer.Sagas;
using Fistix.TaskManager.ServiceLayer;
using Fistix.TaskManager.ViewModel.Validators.Todos;
using FluentValidation.AspNetCore;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
var masterConfig = builder.Configuration.BindMasterConfig();
builder.Services.AddControllers().AddFluentValidation(x => x.RegisterValidatorsFromAssemblyContaining<CreateTodoTaskCommandValidator>());
var enableSprintApproveSaga = builder.Configuration.GetValue("Ai:Features:EnableSprintApproveSaga", false);
builder.Services.AddMicroserviceCommon(
    masterConfig,
    builder.Configuration,
    ServiceLayerHostOptions.AiJobsOnly,
    enableBusOutbox: true,
    enableBusNotifiers: true,
    enableDelayedMessageScheduler: enableSprintApproveSaga,
    configureBus: enableSprintApproveSaga
        ? x =>
        {
            x.AddSagaStateMachine<SprintApproveStateMachine, SprintApproveState>()
                .EntityFrameworkRepository(r =>
                {
                    r.ConcurrencyMode = ConcurrencyMode.Pessimistic;
                    r.ExistingDbContext<WriteEfContext>();
                    r.UsePostgres();
                });
        }
        : null);
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDevelopmentSwagger(masterConfig, title: "AI Jobs");
}

var app = builder.Build();
app.MapDefaultEndpoints();
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing")) Startup.ApplyMigrations(app.Services);
if (!app.Environment.IsEnvironment("Testing")) app.UseHttpsRedirection();
app.UseDevelopmentSwagger(masterConfig);
app.UseMicroservicePipeline(masterConfig);
app.MapControllers();
await app.RunAsync();

public partial class Program;

