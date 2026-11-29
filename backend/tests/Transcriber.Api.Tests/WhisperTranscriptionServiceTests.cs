using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Transcriber.Api.Transcription;

namespace Transcriber.Api.Tests;

public class WhisperTranscriptionServiceTests
{
    [Fact]
    public async Task Posts_the_audio_and_model_to_the_openai_compatible_endpoint_and_returns_the_text()
    {
        var handler = new StubHttpHandler((_, _) => Json(HttpStatusCode.OK, """{"text":"Patient ist mobil."}"""));
        var service = CreateService(handler, o => o.Language = "de");

        var text = await service.TranscribeAsync(Audio("fake-audio"), CancellationToken.None);

        Assert.Equal("Patient ist mobil.", text);
        Assert.Equal("http://whisper.test/v1/audio/transcriptions", handler.LastRequest!.RequestUri!.ToString());
        Assert.Contains("recording.webm", handler.LastRequestBody);
        Assert.Contains("fake-audio", handler.LastRequestBody);
        Assert.Contains("Systran/faster-whisper-small", handler.LastRequestBody);
        Assert.Contains("name=language", handler.LastRequestBody!.Replace("\"", ""));
    }

    [Fact]
    public async Task Sends_no_authorization_header_unless_an_api_key_is_configured()
    {
        var handler = new StubHttpHandler((_, _) => Json(HttpStatusCode.OK, """{"text":"hi"}"""));

        await CreateService(handler).TranscribeAsync(Audio(), CancellationToken.None);
        Assert.Null(handler.LastRequest!.Headers.Authorization);

        await CreateService(handler, o => o.ApiKey = "local-key").TranscribeAsync(Audio(), CancellationToken.None);
        Assert.Equal("Bearer local-key", handler.LastRequest!.Headers.Authorization!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)] // e.g. model not downloaded
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Server_errors_become_transcription_exceptions(HttpStatusCode status)
    {
        var service = CreateService(new StubHttpHandler((_, _) => Json(status, """{"detail":"nope"}""")));

        await Assert.ThrowsAsync<TranscriptionException>(() => service.TranscribeAsync(Audio(), CancellationToken.None));
    }

    [Fact]
    public async Task A_server_that_is_not_running_becomes_a_transcription_exception()
    {
        var service = CreateService(new StubHttpHandler((_, _) => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<TranscriptionException>(() => service.TranscribeAsync(Audio(), CancellationToken.None));
    }

    [Fact]
    public async Task Timeouts_become_transcription_exceptions()
    {
        var handler = new StubHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        });
        var service = CreateService(handler, timeout: TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<TranscriptionException>(() => service.TranscribeAsync(Audio(), CancellationToken.None));
    }

    [Fact]
    public void Provider_Whisper_is_selected_from_configuration_and_needs_no_openai_key()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Transcription:Provider", "Whisper");
            builder.UseSetting("Transcription:OpenAI:ApiKey", "");
        });
        using var scope = factory.Services.CreateScope();

        Assert.IsType<WhisperTranscriptionService>(scope.ServiceProvider.GetRequiredService<ITranscriptionService>());
    }

    private static WhisperTranscriptionService CreateService(
        StubHttpHandler handler, Action<WhisperOptions>? configure = null, TimeSpan? timeout = null)
    {
        var options = new TranscriptionOptions();
        configure?.Invoke(options.Whisper);
        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://whisper.test/v1/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
        };
        return new WhisperTranscriptionService(http, Options.Create(options), NullLogger<WhisperTranscriptionService>.Instance);
    }

    private static AudioInput Audio(string content = "audio") =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(content)), "audio/webm", "webm");

    private static Task<HttpResponseMessage> Json(HttpStatusCode status, string body) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
}
