namespace Transcriber.Api;

public enum TranscriptionProvider
{
    OpenAI,

    /// <summary>Returns a canned transcript, so the app runs end to end without an API key.</summary>
    Fake,

    /// <summary>Self-hosted open-source Whisper (Speaches server). Free, and audio stays on our machines.</summary>
    Whisper,
}

public sealed class TranscriptionOptions
{
    public const string SectionName = "Transcription";

    public TranscriptionProvider Provider { get; set; } = TranscriptionProvider.OpenAI;

    /// <summary>25 MB, the same as OpenAI's own upload limit.</summary>
    public long MaxUploadBytes { get; set; } = 25 * 1024 * 1024;

    public OpenAIOptions OpenAI { get; set; } = new();

    public WhisperOptions Whisper { get; set; } = new();
}

public sealed class WhisperOptions
{
    /// <summary>The Speaches server started with docker (see README).</summary>
    public string BaseUrl { get; set; } = "http://localhost:8000/v1/";

    /// <summary>Optional. Only needed if the server was started with API_KEY.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Multilingual (German + English). "Systran/faster-whisper-medium" is more accurate but slower.</summary>
    public string Model { get; set; } = "Systran/faster-whisper-small";

    /// <summary>Optional ISO-639-1 hint such as "de".</summary>
    public string? Language { get; set; }

    /// <summary>Higher than OpenAI's default: on a laptop CPU, the first request also loads the model.</summary>
    public int TimeoutSeconds { get; set; } = 120;
}

public sealed class OpenAIOptions
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1/";

    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = "gpt-4o-mini-transcribe";

    /// <summary>Optional ISO-639-1 hint such as "de". Improves accuracy and latency.</summary>
    public string? Language { get; set; }

    public int TimeoutSeconds { get; set; } = 60;
}
