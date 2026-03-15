using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Services;

namespace VoiceSynthPlayer.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddVoiceSynthConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<EngineSettings>(configuration.GetSection("Engine"));
        services.Configure<SynthesisSettings>(configuration.GetSection("Synthesis"));
        services.Configure<PlaybackSettings>(configuration.GetSection("Playback"));
        services.Configure<QueueSettings>(configuration.GetSection("Queue"));
        services.Configure<CacheSettings>(configuration.GetSection("Cache"));

        return services;
    }

    public static IServiceCollection AddVoiceSynthServices(
        this IServiceCollection services)
    {
        services.AddSingleton<SpeechJobQueue>();
        services.AddSingleton<PlaybackQueue>();
        services.AddSingleton<JobStatusStore>();
        services.AddSingleton<AudioCacheManager>();
        services.AddTransient<SpeechRequestReceiver>();
        services.AddSingleton<PlaybackManager>();

        services.AddHttpClient<VoiceSynthesisClient>((sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<EngineSettings>>().Value;
            client.BaseAddress = new Uri(settings.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        });

        return services;
    }

    public static IServiceCollection AddVoiceSynthWorkers(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var workerCount = configuration.GetValue("Synthesis:WorkerCount", 1);
        for (var i = 0; i < workerCount; i++)
        {
            services.AddHostedService<SynthesisWorker>();
        }

        services.AddHostedService<PlaybackWorker>();
        services.AddHostedService<CacheCleanupWorker>();

        return services;
    }
}
