using Microsoft.AspNetCore.Mvc;
using Microsoft.Identity.Client;
using PhotoApi.Services;

namespace PhotoApi.Controllers;

[ApiController]
[Route("api")]
public class PhotosController(PhotoCache photoCache, ILogger<PhotosController> logger) : ControllerBase
{
    /// <summary>Serves a photo by its OneDrive path, e.g. GET /api/Camera Roll/image123.jpg</summary>
    [HttpGet("{**path}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Get(string? path, CancellationToken cancellationToken)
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

        return PhysicalFile(photo.FullPath, photo.ContentType, enableRangeProcessing: true);
    }
}
