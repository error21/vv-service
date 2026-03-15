using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace VoiceSynthPlayer.Tests;

public class ApiEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _client;

    public ApiEndpointTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task PostSpeak_EmptyText_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/speak", new { text = "", speaker = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostSpeak_TextTooLong_Returns400()
    {
        var longText = new string('あ', 1001);
        var response = await _client.PostAsJsonAsync("/speak", new { text = longText, speaker = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostSpeak_NegativeSpeaker_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/speak", new { text = "test", speaker = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostSpeak_InvalidSpeedScale_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/speak",
            new { text = "test", speaker = 1, speedScale = 5.0 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostSpeak_ValidRequest_Returns200WithJobId()
    {
        var response = await _client.PostAsJsonAsync("/speak",
            new { text = "テスト", speaker = 1 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(body);
        Assert.True(doc.RootElement.TryGetProperty("jobId", out var jobIdProp));
        Assert.True(Guid.TryParse(jobIdProp.GetString(), out _));
        Assert.Equal("Queued", doc.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task GetJob_UnknownId_Returns404()
    {
        var response = await _client.GetAsync($"/jobs/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetJob_ExistingJob_Returns200()
    {
        // まずジョブを作成
        var speakResponse = await _client.PostAsJsonAsync("/speak",
            new { text = "こんにちは", speaker = 1 });
        var speakBody = JsonDocument.Parse(await speakResponse.Content.ReadAsStringAsync());
        var jobId = speakBody.RootElement.GetProperty("jobId").GetString();

        var response = await _client.GetAsync($"/jobs/{jobId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(jobId, body.RootElement.GetProperty("jobId").GetString());
    }

    [Fact]
    public async Task GetStats_Returns200WithExpectedShape()
    {
        var response = await _client.GetAsync("/stats");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.True(root.TryGetProperty("queuedCount", out _));
        Assert.True(root.TryGetProperty("synthesizingCount", out _));
        Assert.True(root.TryGetProperty("playingCount", out _));
        Assert.True(root.TryGetProperty("cacheHitRate", out _));
        Assert.True(root.TryGetProperty("activePlaybackCount", out _));
        Assert.True(root.TryGetProperty("maxConcurrentPlaybacks", out _));
    }

    [Fact]
    public async Task CancelJob_QueuedJob_Returns200()
    {
        // Create a job first
        var speakResponse = await _client.PostAsJsonAsync("/speak",
            new { text = "キャンセルテスト", speaker = 1 });
        Assert.Equal(HttpStatusCode.OK, speakResponse.StatusCode);

        var speakBody = JsonDocument.Parse(await speakResponse.Content.ReadAsStringAsync());
        var jobId = speakBody.RootElement.GetProperty("jobId").GetString();

        // Cancel the job
        var cancelResponse = await _client.PostAsync($"/jobs/{jobId}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);

        var cancelBody = JsonDocument.Parse(await cancelResponse.Content.ReadAsStringAsync());
        Assert.Equal("Cancelled", cancelBody.RootElement.GetProperty("status").GetString());
        Assert.Equal(jobId, cancelBody.RootElement.GetProperty("jobId").GetString());
    }

    [Fact]
    public async Task CancelJob_UnknownId_Returns404()
    {
        var response = await _client.PostAsync($"/jobs/{Guid.NewGuid()}/cancel", null);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CancelJob_AlreadyCancelled_Returns409()
    {
        // Create a job
        var speakResponse = await _client.PostAsJsonAsync("/speak",
            new { text = "二重キャンセルテスト", speaker = 1 });
        var speakBody = JsonDocument.Parse(await speakResponse.Content.ReadAsStringAsync());
        var jobId = speakBody.RootElement.GetProperty("jobId").GetString();

        // Cancel it once
        var firstCancel = await _client.PostAsync($"/jobs/{jobId}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, firstCancel.StatusCode);

        // Cancel it again — should be 409 Conflict
        var secondCancel = await _client.PostAsync($"/jobs/{jobId}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, secondCancel.StatusCode);
    }
}
