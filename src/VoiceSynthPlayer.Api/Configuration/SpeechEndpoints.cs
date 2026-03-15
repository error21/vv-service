using VoiceSynthPlayer.Models;
using VoiceSynthPlayer.Services;

namespace VoiceSynthPlayer.Configuration;

public static class SpeechEndpoints
{
    public static void MapSpeechEndpoints(this WebApplication app)
    {
        app.MapPost("/speak", HandleSpeak);
        app.MapGet("/jobs/{jobId:guid}", HandleGetJob);
        app.MapPost("/jobs/{jobId:guid}/cancel", HandleCancelJob);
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

        if (request.SpeedScale is < 0.5m or > 2.0m)
            return Results.BadRequest(new { error = "speedScale must be between 0.5 and 2.0" });

        if (request.VolumeScale is < 0.0m or > 2.0m)
            return Results.BadRequest(new { error = "volumeScale must be between 0.0 and 2.0" });

        if (request.PitchScale is < -0.15m or > 0.15m)
            return Results.BadRequest(new { error = "pitchScale must be between -0.15 and 0.15" });

        if (request.IntonationScale is < 0.0m or > 2.0m)
            return Results.BadRequest(new { error = "intonationScale must be between 0.0 and 2.0" });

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

    private static IResult HandleCancelJob(
        Guid jobId,
        SpeechJobQueue jobQueue,
        JobStatusStore statusStore)
    {
        var job = statusStore.TryGet(jobId);
        if (job is null)
            return Results.NotFound();

        if (job.Status == JobStatus.Queued)
        {
            jobQueue.TryCancel(jobId);
            statusStore.UpdateStatus(jobId, JobStatus.Cancelled);
            return Results.Ok(new CancelResponse(jobId, "Cancelled"));
        }

        if (job.Status is JobStatus.Completed or JobStatus.Failed or JobStatus.Cancelled)
            return Results.Conflict(new CancelResponse(jobId, job.Status.ToString(), $"Job is already {job.Status}"));

        // Synthesizing or Playing
        return Results.Conflict(new CancelResponse(jobId, job.Status.ToString(), "Cannot cancel job in progress"));
    }

    private static IResult HandleGetStats(
        SpeechJobQueue jobQueue,
        JobStatusStore statusStore,
        PlaybackManager playbackManager)
    {
        var stats = statusStore.GetStats(
            jobQueue.Count,
            playbackManager.ActivePlaybackCount,
            playbackManager.MaxConcurrentPlaybacks);
        return Results.Ok(stats);
    }
}
