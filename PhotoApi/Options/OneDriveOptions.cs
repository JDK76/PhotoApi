namespace PhotoApi.Options;

public sealed class OneDriveOptions
{
    public const string SectionName = "OneDrive";

    /// <summary>Application (client) ID of the Entra app registration. Public client flows must be enabled.</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>"consumers" for personal Microsoft accounts, "organizations"/"common" or a tenant ID for work/school accounts.</summary>
    public string TenantId { get; set; } = "consumers";

    public static readonly string[] DefaultScopes = ["Files.Read"];

    public static readonly string DefaultTokenCacheFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhotoApi", "msal_token_cache.bin");

    /// <summary>Delegated Graph scopes. Defaults to <see cref="DefaultScopes"/> when empty.</summary>
    public string[] Scopes { get; set; } = [];

    /// <summary>File where the signed-in user's tokens are persisted (encrypted where the OS supports it). Defaults to <see cref="DefaultTokenCacheFile"/> when empty.</summary>
    public string TokenCacheFile { get; set; } = string.Empty;

    public string GraphBaseUrl { get; set; } = "https://graph.microsoft.com/v1.0/";
}
