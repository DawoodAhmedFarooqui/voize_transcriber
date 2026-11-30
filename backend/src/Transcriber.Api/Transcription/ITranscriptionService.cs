namespace Transcriber.Api.Transcription;

/// <summary>
/// Audio handed to a provider. <see cref="FileExtension"/> is what providers use to detect the codec.
/// <see cref="Language"/> is the ISO-639-1 code the user picked, or null to use the configured default / auto-detect.
/// </summary>
public sealed record AudioInput(Stream Content, string MimeType, string FileExtension, string? Language = null);

/// <summary>
/// The only thing the endpoint knows about transcription. Swapping in another provider
/// (self-hosted Whisper, an EU-hosted service) means adding one implementation.
/// </summary>
public interface ITranscriptionService
{
    Task<string> TranscribeAsync(AudioInput audio, CancellationToken cancellationToken);
}

/// <summary>Any provider failure: unreachable, timed out, rejected the request or returned something unexpected.</summary>
public sealed class TranscriptionException(string message, Exception? inner = null) : Exception(message, inner);
