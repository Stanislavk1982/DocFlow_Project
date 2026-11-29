using DocFlow.Processing.Worker.Consumers;
using DocFlow.Shared.Messaging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddDocFlowMassTransit(builder.Configuration, x =>
    x.AddConsumer<DocumentUploadedConsumer>());

var host = builder.Build();
host.Run();
