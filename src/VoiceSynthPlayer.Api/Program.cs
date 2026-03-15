using VoiceSynthPlayer.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddVoiceSynthConfiguration(builder.Configuration)
    .AddVoiceSynthServices()
    .AddVoiceSynthWorkers(builder.Configuration);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});

var app = builder.Build();

app.MapSpeechEndpoints();

app.Run();

// WebApplicationFactory 用
public partial class Program;
