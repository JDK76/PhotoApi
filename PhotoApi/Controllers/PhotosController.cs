using System.ComponentModel.DataAnnotations;
using ImageMagick;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Identity.Client;
using PhotoApi.Security;
using PhotoApi.Services;

namespace PhotoApi.Controllers;

[ApiController]
[Route("api")]
public class PhotosController(PhotoCache photoCache, PhotoPathProtector pathProtector, ILogger<PhotosController> logger) : ControllerBase
{
    private const long MaxProcessingPixels = 100_000_000;

    /// <summary>
    /// Resolves a photo path and returns a protected token for the photo.
    /// </summary>
    /// <param name="path">The photo path to resolve.</param>
    /// <returns>An HTTP 200 response containing the photo token, or an HTTP 400 response if the path is invalid or cannot be encoded.</returns>
    [HttpGet("token/{**path}")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult GetToken(string path)
    {
        if (!photoCache.TryResolve(path, out var photo, out var error))
        {
            return Problem(error, statusCode: StatusCodes.Status400BadRequest);
        }
        var token = pathProtector.Protect(photo.RelativePath);
        if (token.Length > PhotoPathProtector.MaxTokenLength)
        {
            return Problem("The photo path is too long to encode in a URL.", statusCode: StatusCodes.Status400BadRequest);
        }
        return Ok(token);
    }

    /// <summary>Serves a photo using its encrypted path token.</summary>
    /// <param name="token">URL-safe token returned by the token endpoint.</param>
    /// <param name="width">Optional width in pixels (1-8192).</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    [AllowPublic]
    [HttpGet("photo/{token:regex(^[[A-Za-z0-9_-]]+$)}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetByToken(string token, CancellationToken cancellationToken, [FromQuery, Range(1, 8192)] int? width = null)
    {
        if (!pathProtector.TryUnprotect(token, out var path))
        {
            logger.LogWarning("A photo request contained an invalid or unreadable path token.");
            return Problem("The photo token is invalid or cannot be decrypted.", statusCode: StatusCodes.Status400BadRequest);
        }

        return await Get(path, cancellationToken, width);
    }

    /// <summary>Serves a metadata-free photo by its OneDrive path, e.g. GET /api/Camera Roll/image123.jpg?width=800.</summary>
    /// <param name="path">The photo path relative to the OneDrive root.</param>
    /// <param name="width">Optional width in pixels (1-8192). Preserves aspect ratio and applies EXIF orientation before stripping metadata.
    /// All responses are re-encoded in memory with metadata removed, even when width is omitted, and are never saved to disk.
    /// Only untouched originals are stored in the photo cache. HTTP caching policy is not overridden. Unsupported image formats return 415.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    [HttpGet("{**path}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Get(string? path, CancellationToken cancellationToken, [FromQuery, Range(1, 8192)] int? width = null)
    {
        if (!photoCache.TryResolve(path, out var photo, out var error))
        {
            return Problem(error, statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            if (!await photoCache.EnsureCachedAsync(photo, cancellationToken))
            {
                return NotFound();
            }
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Failed to download {Path} from OneDrive.", photo.RelativePath);
            return Problem("Failed to download the photo from OneDrive.", statusCode: StatusCodes.Status502BadGateway);
        }
        catch (MsalException ex)
        {
            logger.LogError(ex, "Unable to authenticate with OneDrive while fetching {Path}.", photo.RelativePath);
            return Problem("Unable to authenticate with OneDrive. Check the server logs.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var format = Path.GetExtension(photo.FullPath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => MagickFormat.Jpeg,
            ".png" => MagickFormat.Png,
            ".gif" => MagickFormat.Gif,
            ".bmp" => MagickFormat.Bmp,
            ".webp" => MagickFormat.WebP,
            ".heic" or ".heif" => MagickFormat.Heic,
            ".tif" or ".tiff" => MagickFormat.Tiff,
            _ => MagickFormat.Unknown
        };
        if (format == MagickFormat.Unknown)
        {
            return Problem("Metadata removal for this image format is not supported.", statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        try
        {
            await using var input = System.IO.File.OpenRead(photo.FullPath);
            using var images = new MagickImageCollection();
            await images.PingAsync(input, new MagickReadSettings { Format = format }, cancellationToken);
            var sourcePixels = images.Sum(image => (double)Math.Max(image.Width, image.Page.Width) * Math.Max(image.Height, image.Page.Height));
            if (sourcePixels > MaxProcessingPixels)
            {
                return Problem("The photo is too large to process safely.", statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            input.Position = 0;
            await images.ReadAsync(input, format, cancellationToken);
            if (format is MagickFormat.Gif or MagickFormat.WebP)
            {
                images.Coalesce();
            }
            double outputPixels = 0;
            foreach (var image in images)
            {
                cancellationToken.ThrowIfCancellationRequested();
                image.AutoOrient();
                if (width.HasValue)
                {
                    var height = Math.Max(1, Math.Round((double)image.Height * width.Value / image.Width));
                    outputPixels += width.Value * height;
                    if (outputPixels > MaxProcessingPixels)
                    {
                        return Problem("The resized photo would be too large.", statusCode: StatusCodes.Status413PayloadTooLarge);
                    }
                    image.Resize(new MagickGeometry((uint)width.Value, (uint)height) { IgnoreAspectRatio = true });
                }
                image.ResetPage();
                image.Strip();
            }

            using var output = new MemoryStream();
            await images.WriteAsync(output, format, cancellationToken);
            return File(output.ToArray(), photo.ContentType, enableRangeProcessing: !width.HasValue);
        }
        catch (MagickMissingDelegateErrorException ex)
        {
            logger.LogWarning(ex, "Metadata removal is not supported for {Path}.", photo.RelativePath);
            return Problem("Metadata removal for this image format is not supported.", statusCode: StatusCodes.Status415UnsupportedMediaType);
        }
        catch (MagickCorruptImageErrorException ex)
        {
            logger.LogWarning(ex, "Unable to process invalid image {Path}.", photo.RelativePath);
            return Problem("The photo could not be decoded for metadata removal.", statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (MagickResourceLimitErrorException ex)
        {
            logger.LogWarning(ex, "Image processing limits exceeded for {Path}.", photo.RelativePath);
            return Problem("The photo is too large to process safely.", statusCode: StatusCodes.Status413PayloadTooLarge);
        }
    }
}
