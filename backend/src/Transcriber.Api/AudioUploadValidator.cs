namespace Transcriber.Api;

public sealed record UploadError(int StatusCode, string Code, string Message);

/// <summary>
/// Pure validation of an uploaded recording, with no ASP.NET dependencies, so it is easy to unit test.
/// </summary>
public static class AudioUploadValidator
{
    // What browsers' MediaRecorder produces (WebM/Ogg on Chrome/Firefox, MP4 on Safari) plus common files.
    // OpenAI detects the codec from the file name, so each type maps to the extension it expects.
    private static readonly Dictionary<string, string> ExtensionsByMimeType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["audio/webm"] = "webm",
        ["video/webm"] = "webm",
        ["audio/ogg"] = "ogg",
        ["audio/mp4"] = "mp4",
        ["audio/x-m4a"] = "m4a",
        ["audio/mpeg"] = "mp3",
        ["audio/wav"] = "wav",
        ["audio/x-wav"] = "wav",
    };

    public static UploadError? Validate(string? contentType, long lengthInBytes, long maxBytes)
    {
        if (lengthInBytes <= 0)
        {
            return new(StatusCodes.Status400BadRequest, "empty_audio", "The recording contains no audio.");
        }

        if (lengthInBytes > maxBytes)
        {
            return TooLarge(maxBytes);
        }

        if (FileExtensionFor(contentType) is null)
        {
            return new(StatusCodes.Status415UnsupportedMediaType, "unsupported_audio_format",
                $"'{contentType}' is not a supported audio format.");
        }

        return null;
    }

    public static UploadError TooLarge(long maxBytes) =>
        new(StatusCodes.Status413PayloadTooLarge, "audio_too_large",
            $"Recordings can be at most {maxBytes / (1024 * 1024.0):0.#} MB.");

    /// <summary>
    /// The optional "language" form field. Empty means auto-detect (null). Otherwise it must be a
    /// two-letter ISO-639-1 code such as "de", which is what OpenAI and Whisper accept.
    /// </summary>
    public static UploadError? ValidateLanguage(string? language, out string? normalized)
    {
        normalized = string.IsNullOrWhiteSpace(language) ? null : language.Trim().ToLowerInvariant();
        if (normalized is null || (normalized.Length == 2 && normalized.All(char.IsAsciiLetterLower)))
        {
            return null;
        }

        normalized = null;
        return new(StatusCodes.Status400BadRequest, "unsupported_language",
            "The language must be a two-letter ISO-639-1 code such as 'de' or 'en'.");
    }

    /// <summary>"audio/webm;codecs=opus" → "webm". Null when the type is not supported.</summary>
    public static string? FileExtensionFor(string? contentType)
    {
        var mimeType = BaseMimeType(contentType);
        return mimeType is not null && ExtensionsByMimeType.TryGetValue(mimeType, out var extension) ? extension : null;
    }

    /// <summary>"audio/webm;codecs=opus" → "audio/webm".</summary>
    public static string? BaseMimeType(string? contentType) =>
        string.IsNullOrWhiteSpace(contentType) ? null : contentType.Split(';')[0].Trim().ToLowerInvariant();
}
