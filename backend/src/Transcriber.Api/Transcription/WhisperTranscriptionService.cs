using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Transcriber.Api.Transcription;

/// <summary>
/// Self-hosted, open-source Whisper via a Speaches server (https://speaches.ai), which runs faster-whisper
/// and exposes an OpenAI-compatible <c>POST /v1/audio/transcriptions</c>. Audio never leaves our infrastructure.
/// Every failure becomes a <see cref="TranscriptionException"/>, exactly like the OpenAI provider.
/// </summary>
public sealed class WhisperTranscriptionService(
    HttpClient http,
    IOptions<TranscriptionOptions> options,
    ILogger<WhisperTranscriptionService> logger) : ITranscriptionService
{
    public async Task<string> TranscribeAsync(AudioInput audio, CancellationToken cancellationToken)
    {
        var settings = options.Value.Whisper;

        using var form = new MultipartFormDataContent();
        var file = new StreamContent(audio.Content);
        file.Headers.ContentType = new MediaTypeHeaderValue(audio.MimeType);
        form.Add(file, "file", $"recording.{audio.FileExtension}");
        form.Add(new StringContent(settings.Model), "model");
        var language = audio.Language ?? settings.Language; // the user's choice wins over the configured default
        if (!string.IsNullOrWhiteSpace(language))
        {
            form.Add(new StringContent(language), "language");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "audio/transcriptions") { Content = form };
        if (!string.IsNullOrWhiteSpace(settings.ApiKey)) // only needed if the server was started with API_KEY
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TranscriptionException("The Whisper server did not respond in time.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TranscriptionException("Could not reach the Whisper server. Is it running?", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning("Whisper server returned {StatusCode}: {Body}", (int)response.StatusCode, body[..Math.Min(body.Length, 500)]);
                throw new TranscriptionException($"Whisper server returned HTTP {(int)response.StatusCode}.");
            }

            try
            {
                var payload = await response.Content.ReadFromJsonAsync<WhisperResponse>(cancellationToken);
                return payload?.Text ?? throw new TranscriptionException("Whisper response contained no text.");
            }
            catch (JsonException ex)
            {
                throw new TranscriptionException("Whisper server returned invalid JSON.", ex);
            }
        }
    }

    private sealed record WhisperResponse([property: JsonPropertyName("text")] string? Text);
}
