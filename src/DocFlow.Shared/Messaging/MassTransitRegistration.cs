using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DocFlow.Shared.Messaging;

public static class MassTransitRegistration
{
    /// <summary>
    /// Registers MassTransit with the RabbitMQ transport. Each service passes its own consumers;
    /// the transport setup is the same everywhere.
    /// </summary>
    public static IServiceCollection AddDocFlowMassTransit(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IBusRegistrationConfigurator> registerConsumers)
    {
        // Fail at startup (not at the first message) if the settings are missing.
        services.AddOptions<RabbitMqOptions>()
            .Bind(configuration.GetSection(RabbitMqOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddMassTransit(x =>
        {
            // Queue names from consumer type: DocumentUploadedConsumer -> "document-uploaded".
            x.SetKebabCaseEndpointNameFormatter();

            registerConsumers(x);

            x.UsingRabbitMq((context, cfg) =>
            {
                var options = context.GetRequiredService<IOptions<RabbitMqOptions>>().Value;

                cfg.Host(options.Host, options.VirtualHost, h =>
                {
                    h.Username(options.Username);
                    h.Password(options.Password);
                });

                // Creates one receive endpoint (queue) per registered consumer and binds it
                // to the exchanges of the message types it consumes.
                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }
}
