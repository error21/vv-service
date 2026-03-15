using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class VoiceSynthesisClient
{
    private readonly HttpClient _httpClient;
    private readonly int _maxRetryCount;
    private readonly ILogger<VoiceSynthesisClient> _logger;

    public VoiceSynthesisClient(
        HttpClient httpClient,
        IOptions<EngineSettings> engineSettings,
        ILogger<VoiceSynthesisClient> logger)
    {
        _httpClient = httpClient;
        _maxRetryCount = engineSettings.Value.MaxRetryCount;
        _logger = logger;
    }

    public async Task<byte[]> SynthesizeAsync(SpeechJob job, CancellationToken ct)
    {
        // Step 1: /audio_query
        var encodedText = Uri.EscapeDataString(job.Text);
        var queryUrl = $"/audio_query?speaker={job.Speaker}&text={encodedText}";

        _logger.LogInformation("Job {JobId}: calling /audio_query (speaker={Speaker})",
            job.JobId, job.Speaker);
        var queryJson = await PostStringWithRetryAsync(queryUrl, null, ct);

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

        _logger.LogInformation("Job {JobId}: calling /synthesis", job.JobId);
        return await PostBytesWithRetryAsync(synthesisUrl, content, ct);
    }

    private Task<string> PostStringWithRetryAsync(string url, HttpContent? content, CancellationToken ct) =>
        PostWithRetryAsync(url, content, ct, static (r, c) => r.Content.ReadAsStringAsync(c));

    private Task<byte[]> PostBytesWithRetryAsync(string url, HttpContent? content, CancellationToken ct) =>
        PostWithRetryAsync(url, content, ct, static (r, c) => r.Content.ReadAsByteArrayAsync(c));

    private async Task<T> PostWithRetryAsync<T>(
        string url, HttpContent? content, CancellationToken ct,
        Func<HttpResponseMessage, CancellationToken, Task<T>> readResponse)
    {
        Exception? lastException = null;

        for (var attempt = 0; attempt <= _maxRetryCount; attempt++)
        {
            if (attempt > 0)
            {
                _logger.LogWarning("Retrying {Url} (attempt {Attempt}/{Max})",
                    url, attempt + 1, _maxRetryCount + 1);
                await Task.Delay(500 * attempt, ct);
            }

            try
            {
                var response = await _httpClient.PostAsync(url, content, ct);

                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync(ct);
                    var msg = $"Engine returned {(int)response.StatusCode} {response.ReasonPhrase} for {url}: {body}";

                    if (attempt < _maxRetryCount)
                    {
                        _logger.LogWarning(msg);
                        lastException = new HttpRequestException(msg);
                        continue;
                    }

                    throw new HttpRequestException(msg);
                }

                return await readResponse(response, ct);
            }
            catch (HttpRequestException ex) when (attempt < _maxRetryCount)
            {
                _logger.LogWarning(ex, "HTTP error on {Url}, will retry", url);
                lastException = ex;
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested && attempt < _maxRetryCount)
            {
                _logger.LogWarning("Timeout on {Url}, will retry", url);
                lastException = ex;
            }
        }

        throw lastException ?? new InvalidOperationException("Unexpected retry state");
    }
}
