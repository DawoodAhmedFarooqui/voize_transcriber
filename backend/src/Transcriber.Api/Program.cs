using Microsoft.Extensions.Options;
using Transcriber.Api;
using Transcriber.Api.Transcription;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

// Configuration: appsettings.json "Transcription" section, overridable with env vars (Transcription__OpenAI__Model=...).
builder.Services.AddOptions<TranscriptionOptions>()
    .Bind(builder.Configuration.GetSection(TranscriptionOptions.SectionName))
    .PostConfigure<IConfiguration>((options, config) =>
    {
        // Also accept the conventional OPENAI_API_KEY variable.
        if (string.IsNullOrWhiteSpace(options.OpenAI.ApiKey))
        {
            options.OpenAI.ApiKey = config["OPENAI_API_KEY"] ?? string.Empty;
        }
    })
    .Validate(o => o.Provider != TranscriptionProvider.OpenAI || !string.IsNullOrWhiteSpace(o.OpenAI.ApiKey),
        "No OpenAI API key configured. Set OPENAI_API_KEY, or run with Transcription__Provider=Fake.")
    .Validate(o => o.MaxUploadBytes > 0, "Transcription:MaxUploadBytes must be positive.")
    .ValidateOnStart(); // fail at boot with a clear message, not on the first request

// Transcription providers. The endpoint only depends on ITranscriptionService.
builder.Services.AddHttpClient<OpenAiTranscriptionService>((sp, client) =>
{
    var openAi = sp.GetRequiredService<IOptions<TranscriptionOptions>>().Value.OpenAI;
    client.BaseAddress = new Uri(openAi.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(openAi.TimeoutSeconds);
});
builder.Services.AddHttpClient<WhisperTranscriptionService>((sp, client) =>
{
    var whisper = sp.GetRequiredService<IOptions<TranscriptionOptions>>().Value.Whisper;
    client.BaseAddress = new Uri(whisper.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(whisper.TimeoutSeconds);
});
builder.Services.AddSingleton<FakeTranscriptionService>();
builder.Services.AddTransient<ITranscriptionService>(sp =>
    sp.GetRequiredService<IOptions<TranscriptionOptions>>().Value.Provider switch
    {
        TranscriptionProvider.Fake => sp.GetRequiredService<FakeTranscriptionService>(),
        TranscriptionProvider.Whisper => sp.GetRequiredService<WhisperTranscriptionService>(),
        _ => sp.GetRequiredService<OpenAiTranscriptionService>(),
    });

var app = builder.Build();

app.UseExceptionHandler();
app.MapHealthChecks("/healthz");
app.MapTranscriptionEndpoint();

app.Run();

// Lets WebApplicationFactory<Program> boot the app in integration tests.
public partial class Program { }
