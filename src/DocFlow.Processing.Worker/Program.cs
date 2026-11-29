using DocFlow.Shared.Messaging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDocFlowMassTransit(builder.Configuration, _ => { });

var host = builder.Build();
host.Run();
