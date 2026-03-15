using VoiceSynthPlayer.Models;
using VoiceSynthPlayer.Services;

namespace VoiceSynthPlayer.Configuration;

public static class SpeechEndpoints
{
    public static void MapSpeechEndpoints(this WebApplication app)
    {
        app.MapPost("/speak", HandleSpeak);
        app.MapGet("/jobs/{jobId:guid}", HandleGetJob);
        app.MapGet("/stats", HandleGetStats);
    }

    private static IResult HandleSpeak(
        SpeakRequest request,
        SpeechRequestReceiver receiver)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return Results.BadRequest(new { error = "text is required" });

        if (request.Text.Length > 1000)
            return Results.BadRequest(new { error = "text exceeds maximum length (1000)" });

        if (request.Speaker < 0)
            return Results.BadRequest(new { error = "speaker must be non-negative" });

        var result = receiver.Accept(request);

        return result.IsSuccess
            ? Results.Ok(new SpeakResponse(result.JobId, "Queued"))
            : Results.Problem(result.ErrorMessage, statusCode: 503);
    }

    private static IResult HandleGetJob(
        Guid jobId,
        JobStatusStore statusStore)
    {
        var job = statusStore.TryGet(jobId);
        if (job is null)
            return Results.NotFound();

        return Results.Ok(new JobStatusResponse(
            job.JobId,
            job.Status.ToString(),
            job.WavPath,
            job.ErrorMessage));
    }

    private static IResult HandleGetStats(
        SpeechJobQueue jobQueue,
        JobStatusStore statusStore)
    {
        var stats = statusStore.GetStats(jobQueue.Count);
        return Results.Ok(stats);
    }
}
