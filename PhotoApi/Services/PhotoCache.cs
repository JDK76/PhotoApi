using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using PhotoApi.Options;

namespace PhotoApi.Services;

public sealed record CachedPhoto(string RelativePath, string FullPath, string ContentType);

public sealed class PhotoCache
{
    private static readonly char[] InvalidSegmentChars = Path.GetInvalidFileNameChars();

    private readonly OneDriveClient _oneDrive;
    private readonly ILogger<PhotoCache> _logger;
    private readonly string _root;
    private readonly HashSet<string> _allowedExtensions;
    private readonly FileExtensionContentTypeProvider _contentTypes = new();

    public PhotoCache(
        OneDriveClient oneDrive,
        IOptions<PhotoCacheOptions> options,
        IWebHostEnvironment environment,
        ILogger<PhotoCache> logger)
    {
        _oneDrive = oneDrive;
        _logger = logger;
        _root = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.CachePath)));
        _allowedExtensions = new HashSet<string>(options.Value.AllowedExtensions, StringComparer.OrdinalIgnoreCase);
        _contentTypes.Mappings.TryAdd(".heic", "image/heic");
        _contentTypes.Mappings.TryAdd(".heif", "image/heif");
    }

    /// <summary>Validates a requested path and maps it to a location inside the cache folder.</summary>
    public bool TryResolve(string? requestedPath, [NotNullWhen(true)] out CachedPhoto? photo, [NotNullWhen(false)] out string? error)
    {
        photo = null;
        var segments = (requestedPath ?? string.Empty)
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0)
        {
            error = "A file path is required.";
            return false;
        }

        if (segments.Any(s => s is "." or ".." || s.IndexOfAny(InvalidSegmentChars) >= 0))
        {
            error = "The path contains invalid segments or characters.";
            return false;
        }

        var extension = Path.GetExtension(segments[^1]);
        if (!_allowedExtensions.Contains(extension))
        {
            error = $"Files of type '{extension}' are not supported.";
            return false;
        }

        var fullPath = Path.GetFullPath(Path.Combine([_root, .. segments]));
        if (!fullPath.StartsWith(_root + Path.DirectorySeparatorChar, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal))
        {
            error = "The path is outside the photo cache.";
            return false;
        }

        if (!_contentTypes.TryGetContentType(fullPath, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        photo = new CachedPhoto(string.Join('/', segments), fullPath, contentType);
        error = null;
        return true;
    }

    /// <summary>Ensures the photo exists in the cache, downloading it from OneDrive if needed. Returns false if it doesn't exist in OneDrive.</summary>
    public async Task<bool> EnsureCachedAsync(CachedPhoto photo, CancellationToken cancellationToken)
    {
        if (File.Exists(photo.FullPath))
        {
            return true;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(photo.FullPath)!);

        // Download to a temp file and move into place so a partial download is never served.
        var tempPath = $"{photo.FullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            bool found;
            await using (var file = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                found = await _oneDrive.DownloadAsync(photo.RelativePath, file, cancellationToken);
            }

            if (!found)
            {
                _logger.LogInformation("Photo {Path} was not found in OneDrive.", photo.RelativePath);
                return false;
            }

            File.Move(tempPath, photo.FullPath, overwrite: true);
            _logger.LogInformation("Cached photo {Path} from OneDrive.", photo.RelativePath);
            return true;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
