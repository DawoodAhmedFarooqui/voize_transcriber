using System.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Transcriber.Api.Transcription;

namespace Transcriber.Api;

public sealed record TranscriptionResponse(string Text);

public static class TranscriptionEndpoint
{
    public const string Route = "/api/transcriptions";
    public const string AudioField = "audio";

    public static void MapTranscriptionEndpoint(this IEndpointRouteBuilder app) =>
        app.MapPost(Route, HandleAsync)
            .Produces<TranscriptionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

    // The form is read by hand (instead of binding IFormFile) so every failure returns our own
    // problem+json response with a stable "code" the frontend can turn into a message.
    private static async Task<IResult> HandleAsync(
        HttpRequest request,
        ITranscriptionService transcriber,
        IOptions<TranscriptionOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(typeof(TranscriptionEndpoint));
        var maxBytes = options.Value.MaxUploadBytes;

        // Stop reading oversized bodies early. The extra 64 KB leaves room for multipart headers.
        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } sizeLimit)
        {
            sizeLimit.MaxRequestBodySize = maxBytes + 64 * 1024;
        }

        if (!request.HasFormContentType)
        {
            return Problem(new(StatusCodes.Status400BadRequest, "invalid_upload",
                $"Send the recording as multipart/form-data in a field named '{AudioField}'."));
        }

        IFormFile? file;
        try
        {
            var form = await request.ReadFormAsync(cancellationToken);
            file = form.Files.GetFile(AudioField);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Problem(AudioUploadValidator.TooLarge(maxBytes));
        }
        catch (InvalidDataException)
        {
            return Problem(new(StatusCodes.Status400BadRequest, "invalid_upload", "The multipart form could not be read."));
        }

        if (file is null)
        {
            return Problem(new(StatusCodes.Status400BadRequest, "invalid_upload", $"No file in the '{AudioField}' field."));
        }

        if (AudioUploadValidator.Validate(file.ContentType, file.Length, maxBytes) is { } error)
        {
            return Problem(error);
        }

        var audio = new AudioInput(
            file.OpenReadStream(),
            AudioUploadValidator.BaseMimeType(file.ContentType)!,
            AudioUploadValidator.FileExtensionFor(file.ContentType)!);

        var stopwatch = Stopwatch.StartNew();
        try
        {
            await using (audio.Content)
            {
                var text = await transcriber.TranscribeAsync(audio, cancellationToken);

                // Only metadata is logged: transcripts may contain personal or health data.
                logger.LogInformation("Transcribed {Bytes} bytes of {MimeType} in {ElapsedMs} ms",
                    file.Length, audio.MimeType, stopwatch.ElapsedMilliseconds);

                return Results.Ok(new TranscriptionResponse(text.Trim()));
            }
        }
        catch (TranscriptionException ex)
        {
            // Provider details go to the log, never to the client.
            logger.LogWarning(ex, "Transcription failed after {ElapsedMs} ms", stopwatch.ElapsedMilliseconds);
            return Problem(new(StatusCodes.Status502BadGateway, "transcription_failed",
                "The recording could not be transcribed. Please try again."));
        }
    }

    /// <summary>RFC 7807 problem response with a machine-readable "code" extension.</summary>
    private static IResult Problem(UploadError error) =>
        Results.Problem(
            detail: error.Message,
            statusCode: error.StatusCode,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
}
