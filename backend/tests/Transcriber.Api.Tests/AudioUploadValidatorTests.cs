using Microsoft.AspNetCore.Http;

namespace Transcriber.Api.Tests;

public class AudioUploadValidatorTests
{
    private const long MaxBytes = 1_000;

    [Theory]
    [InlineData("audio/webm", "webm")]
    [InlineData("audio/webm;codecs=opus", "webm")] // Chrome, Firefox
    [InlineData("AUDIO/WEBM; codecs=opus", "webm")]
    [InlineData("audio/ogg;codecs=opus", "ogg")]
    [InlineData("audio/mp4", "mp4")] // Safari
    [InlineData("audio/mpeg", "mp3")]
    [InlineData("audio/x-wav", "wav")]
    public void Accepts_browser_formats_and_maps_them_to_the_file_extension_providers_expect(string contentType, string extension)
    {
        Assert.Null(AudioUploadValidator.Validate(contentType, 10, MaxBytes));
        Assert.Equal(extension, AudioUploadValidator.FileExtensionFor(contentType));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("text/plain")]
    [InlineData("application/octet-stream")]
    public void Rejects_unsupported_formats_with_415(string? contentType)
    {
        var error = AudioUploadValidator.Validate(contentType, 10, MaxBytes);

        Assert.Equal(StatusCodes.Status415UnsupportedMediaType, error!.StatusCode);
        Assert.Equal("unsupported_audio_format", error.Code);
    }

    [Fact]
    public void Rejects_empty_recordings_with_400()
    {
        var error = AudioUploadValidator.Validate("audio/webm", 0, MaxBytes);

        Assert.Equal(StatusCodes.Status400BadRequest, error!.StatusCode);
        Assert.Equal("empty_audio", error.Code);
    }

    [Fact]
    public void Accepts_a_recording_exactly_at_the_limit_and_rejects_one_byte_more_with_413()
    {
        Assert.Null(AudioUploadValidator.Validate("audio/webm", MaxBytes, MaxBytes));

        var error = AudioUploadValidator.Validate("audio/webm", MaxBytes + 1, MaxBytes);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, error!.StatusCode);
        Assert.Equal("audio_too_large", error.Code);
    }

    [Fact]
    public void Strips_codec_parameters_from_the_mime_type()
    {
        Assert.Equal("audio/webm", AudioUploadValidator.BaseMimeType("Audio/WebM; codecs=opus"));
    }
}
