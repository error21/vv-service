using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class VoiceSynthesisClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<VoiceSynthesisClient> _logger;

    public VoiceSynthesisClient(HttpClient httpClient, ILogger<VoiceSynthesisClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<byte[]> SynthesizeAsync(SpeechJob job, CancellationToken ct)
    {
        // Step 1: /audio_query
        var encodedText = Uri.EscapeDataString(job.Text);
        var queryUrl = $"/audio_query?speaker={job.Speaker}&text={encodedText}";

        _logger.LogDebug("Calling /audio_query for job {JobId}", job.JobId);
        var queryResponse = await _httpClient.PostAsync(queryUrl, null, ct);
        queryResponse.EnsureSuccessStatusCode();

        var queryJson = await queryResponse.Content.ReadAsStringAsync(ct);

        // Step 2: パラメータ編集
        var queryNode = JsonNode.Parse(queryJson)!;
        queryNode["speedScale"] = (double)job.SpeedScale;
        queryNode["volumeScale"] = (double)job.VolumeScale;
        queryNode["pitchScale"] = (double)job.PitchScale;
        queryNode["intonationScale"] = (double)job.IntonationScale;

        var editedQuery = queryNode.ToJsonString();

        // Step 3: /synthesis
        var synthesisUrl = $"/synthesis?speaker={job.Speaker}";
        var content = new StringContent(editedQuery, Encoding.UTF8, "application/json");

        _logger.LogDebug("Calling /synthesis for job {JobId}", job.JobId);
        var synthesisResponse = await _httpClient.PostAsync(synthesisUrl, content, ct);
        synthesisResponse.EnsureSuccessStatusCode();

        return await synthesisResponse.Content.ReadAsByteArrayAsync(ct);
    }
}
