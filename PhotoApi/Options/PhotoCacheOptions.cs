namespace PhotoApi.Options;

public sealed class PhotoCacheOptions
{
    public const string SectionName = "PhotoCache";

    /// <summary>Folder where downloaded photos are cached. Relative paths are resolved against the content root.</summary>
    public string CachePath { get; set; } = "PhotoCache";

    public static readonly string[] DefaultAllowedExtensions =
        [".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif", ".tif", ".tiff"];

    /// <summary>File extensions that may be served. Defaults to <see cref="DefaultAllowedExtensions"/> when empty.</summary>
    public string[] AllowedExtensions { get; set; } = [];
}
