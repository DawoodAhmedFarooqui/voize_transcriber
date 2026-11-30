using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Transcriber.Api.Transcription;

namespace Transcriber.Api.Tests;

public class OpenAiTranscriptionServiceTests
{
    [Fact]
    public async Task Posts_the_audio_model_and_api_key_and_returns_the_text()
    {
        var handler = new StubHttpHandler((_, _) => Json(HttpStatusCode.OK, """{"text":"Hallo Welt"}"""));
        var service = CreateService(handler, language: "de");

        var text = await service.TranscribeAsync(Audio("fake-audio"), CancellationToken.None);

        Assert.Equal("Hallo Welt", text);
        var request = handler.LastRequest!;
        Assert.Equal("https://openai.test/v1/audio/transcriptions", request.RequestUri!.ToString());
        Assert.Equal("Bearer sk-test", request.Headers.Authorization!.ToString());
        Assert.Contains("recording.webm", handler.LastRequestBody); // the extension tells OpenAI the format
        Assert.Contains("fake-audio", handler.LastRequestBody);
        Assert.Contains("gpt-4o-mini-transcribe", handler.LastRequestBody);
        Assert.Contains("name=language", handler.LastRequestBody!.Replace("\"", ""));
    }

    [Fact]
    public async Task The_requested_language_overrides_the_configured_one()
    {
        var handler = new StubHttpHandler((_, _) => Json(HttpStatusCode.OK, """{"text":"Hello"}"""));
        var service = CreateService(handler, language: "de");

        await service.TranscribeAsync(Audio() with { Language = "en" }, CancellationToken.None);

        var body = handler.LastRequestBody!.Replace("\"", "");
        Assert.Matches(@"name=language\s+en\s", body);
        Assert.DoesNotMatch(@"name=language\s+de\s", body);
    }

    [Fact]
    public async Task Sends_no_language_when_none_is_requested_or_configured()
    {
        var handler = new StubHttpHandler((_, _) => Json(HttpStatusCode.OK, """{"text":"Hello"}"""));

        await CreateService(handler).TranscribeAsync(Audio(), CancellationToken.None);

        Assert.DoesNotContain("name=language", handler.LastRequestBody!.Replace("\"", ""));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Provider_errors_become_transcription_exceptions(HttpStatusCode status)
    {
        var service = CreateService(new StubHttpHandler((_, _) => Json(status, """{"error":{"message":"nope"}}""")));

        await Assert.ThrowsAsync<TranscriptionException>(() => service.TranscribeAsync(Audio(), CancellationToken.None));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    public async Task Unexpected_response_bodies_become_transcription_exceptions(string body)
    {
        var service = CreateService(new StubHttpHandler((_, _) => Json(HttpStatusCode.OK, body)));

        await Assert.ThrowsAsync<TranscriptionException>(() => service.TranscribeAsync(Audio(), CancellationToken.None));
    }

    [Fact]
    public async Task Network_failures_become_transcription_exceptions()
    {
        var service = CreateService(new StubHttpHandler((_, _) => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<TranscriptionException>(() => service.TranscribeAsync(Audio(), CancellationToken.None));
    }

    [Fact]
    public async Task Timeouts_become_transcription_exceptions()
    {
        var service = CreateService(Hanging(), timeout: TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<TranscriptionException>(() => service.TranscribeAsync(Audio(), CancellationToken.None));
    }

    [Fact]
    public async Task A_client_that_disconnects_is_not_reported_as_a_provider_failure()
    {
        var service = CreateService(Hanging());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.TranscribeAsync(Audio(), cts.Token));
        Assert.IsNotType<TranscriptionException>(ex);
    }

    private static OpenAiTranscriptionService CreateService(StubHttpHandler handler, string? language = null, TimeSpan? timeout = null)
    {
        var options = new TranscriptionOptions { OpenAI = { ApiKey = "sk-test", Language = language } };
        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://openai.test/v1/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
        };
        return new OpenAiTranscriptionService(http, Options.Create(options), NullLogger<OpenAiTranscriptionService>.Instance);
    }

    private static StubHttpHandler Hanging() => new(async (_, ct) =>
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("unreachable");
    });

    private static AudioInput Audio(string content = "audio") =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(content)), "audio/webm", "webm");

    private static Task<HttpResponseMessage> Json(HttpStatusCode status, string body) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
}

internal sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }

    public string? LastRequestBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return await respond(request, cancellationToken);
    }
}
