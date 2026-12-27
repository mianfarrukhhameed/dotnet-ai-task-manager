using MassTransit;
using Microsoft.Extensions.Configuration;

namespace Fistix.TaskManager.ApiHost.Shared.Extensions;

public static class MassTransitEndpointNameExtensions
{
    public static void UseConfiguredEndpointNames(this IBusRegistrationConfigurator configurator, IConfiguration configuration)
    {
        var prefix = configuration["MassTransit:EndpointPrefix"];
        if (string.IsNullOrWhiteSpace(prefix))
        {
            configurator.SetKebabCaseEndpointNameFormatter();
            return;
        }

        configurator.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(prefix, includeNamespace: false));
    }
}
