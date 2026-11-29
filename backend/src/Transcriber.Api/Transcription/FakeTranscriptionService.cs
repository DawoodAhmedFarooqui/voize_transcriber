namespace Transcriber.Api.Transcription;

/// <summary>
/// Offline provider for local development and demos. Reads the upload and returns a canned
/// transcript after a short delay, so the loading state is visible.
/// </summary>
public sealed class FakeTranscriptionService : ITranscriptionService
{
    public async Task<string> TranscribeAsync(AudioInput audio, CancellationToken cancellationToken)
    {
        await audio.Content.CopyToAsync(Stream.Null, cancellationToken);
        await Task.Delay(TimeSpan.FromMilliseconds(800), cancellationToken);

        return $"This is a fake transcript of your {audio.FileExtension} recording. " +
               "Set OPENAI_API_KEY and remove Transcription__Provider=Fake to get real transcriptions.";
    }
}
