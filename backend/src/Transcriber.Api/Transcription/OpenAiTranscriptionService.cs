using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Transcriber.Api.Transcription;

/// <summary>
/// Calls OpenAI's <c>POST /audio/transcriptions</c>. Every provider failure becomes a
/// <see cref="TranscriptionException"/>, so callers never deal with OpenAI-specific errors.
/// </summary>
public sealed class OpenAiTranscriptionService(
    HttpClient http,
    IOptions<TranscriptionOptions> options,
    ILogger<OpenAiTranscriptionService> logger) : ITranscriptionService
{
    public async Task<string> TranscribeAsync(AudioInput audio, CancellationToken cancellationToken)
    {
        var settings = options.Value.OpenAI;

        using var form = new MultipartFormDataContent();
        var file = new StreamContent(audio.Content);
        file.Headers.ContentType = new MediaTypeHeaderValue(audio.MimeType);
        form.Add(file, "file", $"recording.{audio.FileExtension}"); // OpenAI detects the format from the extension
        form.Add(new StringContent(settings.Model), "model");
        var language = audio.Language ?? settings.Language; // the user's choice wins over the configured default
        if (!string.IsNullOrWhiteSpace(language))
        {
            form.Add(new StringContent(language), "language");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "audio/transcriptions") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient.Timeout shows up as a cancellation the caller did not ask for.
            throw new TranscriptionException("OpenAI did not respond in time.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TranscriptionException("Could not reach OpenAI.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning("OpenAI returned {StatusCode}: {Body}", (int)response.StatusCode, body[..Math.Min(body.Length, 500)]);
                throw new TranscriptionException($"OpenAI returned HTTP {(int)response.StatusCode}.");
            }

            try
            {
                var payload = await response.Content.ReadFromJsonAsync<OpenAiResponse>(cancellationToken);
                return payload?.Text ?? throw new TranscriptionException("OpenAI response contained no text.");
            }
            catch (JsonException ex)
            {
                throw new TranscriptionException("OpenAI returned invalid JSON.", ex);
            }
        }
    }

    private sealed record OpenAiResponse([property: JsonPropertyName("text")] string? Text);
}
