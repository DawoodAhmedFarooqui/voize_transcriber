using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Transcriber.Api.Transcription;

namespace Transcriber.Api.Tests;

/// <summary>
/// Boots the real ASP.NET pipeline (routing, form parsing, problem details)
/// with the transcription provider replaced by a stub.
/// </summary>
public sealed class TranscriptionEndpointTests : IDisposable
{
    private const int MaxUploadBytes = 1024;

    private readonly StubTranscriptionService _transcriber = new();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public TranscriptionEndpointTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Transcription:Provider", "Fake");
            builder.UseSetting("Transcription:MaxUploadBytes", MaxUploadBytes.ToString());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ITranscriptionService>();
                services.AddSingleton<ITranscriptionService>(_transcriber);
            });
        });
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Returns_the_transcript_for_a_valid_recording()
    {
        _transcriber.Respond = () => "  Blutdruck 120 zu 80.  ";

        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm("webm-bytes"u8.ToArray(), "audio/webm;codecs=opus"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TranscriptionResponse>();
        Assert.Equal("Blutdruck 120 zu 80.", body!.Text); // trimmed

        var received = _transcriber.LastAudio!;
        Assert.Equal("audio/webm", received.MimeType);
        Assert.Equal("webm", received.FileExtension);
        Assert.Equal("webm-bytes", received.Content);
        Assert.Null(received.Language); // no field → provider default / auto-detect
    }

    [Theory]
    [InlineData("de", "de")]
    [InlineData(" EN ", "en")]
    [InlineData("", null)] // "Auto-detect" in the UI
    public async Task Passes_the_selected_language_to_the_provider(string sent, string? expected)
    {
        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm([1, 2, 3], "audio/webm", language: sent));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, _transcriber.LastAudio!.Language);
    }

    [Theory]
    [InlineData("german")]
    [InlineData("d3")]
    public async Task Returns_400_for_an_invalid_language(string language)
    {
        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm([1, 2, 3], "audio/webm", language: language));

        await AssertProblem(response, HttpStatusCode.BadRequest, "unsupported_language");
        Assert.Null(_transcriber.LastAudio);
    }

    [Fact]
    public async Task Returns_400_when_the_audio_field_is_missing()
    {
        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm([1, 2, 3], "audio/webm", fieldName: "other"));

        await AssertProblem(response, HttpStatusCode.BadRequest, "invalid_upload");
        Assert.Null(_transcriber.LastAudio);
    }

    [Fact]
    public async Task Returns_400_when_the_body_is_not_multipart()
    {
        using var response = await _client.PostAsJsonAsync(TranscriptionEndpoint.Route, new { audio = "base64?" });

        await AssertProblem(response, HttpStatusCode.BadRequest, "invalid_upload");
    }

    [Fact]
    public async Task Returns_400_for_an_empty_recording()
    {
        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm([], "audio/webm"));

        await AssertProblem(response, HttpStatusCode.BadRequest, "empty_audio");
    }

    [Fact]
    public async Task Returns_413_when_the_recording_is_over_the_configured_limit()
    {
        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm(new byte[MaxUploadBytes + 1], "audio/webm"));

        await AssertProblem(response, HttpStatusCode.RequestEntityTooLarge, "audio_too_large");
        Assert.Null(_transcriber.LastAudio);
    }

    [Fact]
    public async Task Returns_415_for_a_non_audio_file()
    {
        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm([1, 2, 3], "text/plain"));

        await AssertProblem(response, HttpStatusCode.UnsupportedMediaType, "unsupported_audio_format");
    }

    [Fact]
    public async Task Returns_502_when_the_provider_fails_without_leaking_its_details()
    {
        _transcriber.Respond = () => throw new TranscriptionException("provider said no: sk-secret-details");

        using var response = await _client.PostAsync(TranscriptionEndpoint.Route, AudioForm([1, 2, 3], "audio/webm"));

        var problem = await AssertProblem(response, HttpStatusCode.BadGateway, "transcription_failed");
        Assert.DoesNotContain("sk-secret", problem.GetRawText());
    }

    [Fact]
    public async Task Health_endpoint_reports_healthy()
    {
        Assert.Equal("Healthy", await _client.GetStringAsync("/healthz"));
    }

    private static MultipartFormDataContent AudioForm(
        byte[] audio, string contentType, string fieldName = TranscriptionEndpoint.AudioField, string? language = null)
    {
        var file = new ByteArrayContent(audio);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        var form = new MultipartFormDataContent { { file, fieldName, "recording" } };
        if (language is not null)
        {
            form.Add(new StringContent(language), TranscriptionEndpoint.LanguageField);
        }
        return form;
    }

    private static async Task<JsonElement> AssertProblem(HttpResponseMessage response, HttpStatusCode expectedStatus, string expectedCode)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        return problem;
    }
}

internal sealed record ReceivedAudio(string MimeType, string FileExtension, string Content, string? Language);

internal sealed class StubTranscriptionService : ITranscriptionService
{
    public Func<string> Respond { get; set; } = () => "stub transcript";

    public ReceivedAudio? LastAudio { get; private set; }

    public async Task<string> TranscribeAsync(AudioInput audio, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(audio.Content, Encoding.UTF8);
        LastAudio = new ReceivedAudio(audio.MimeType, audio.FileExtension, await reader.ReadToEndAsync(cancellationToken), audio.Language);
        return Respond();
    }
}
