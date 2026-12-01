using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using PhotoApi.Options;

namespace PhotoApi.Services;

/// <summary>
/// Acquires Microsoft Graph access tokens for the configured OneDrive account.
/// The first sign-in uses the device code flow (instructions are written to the log);
/// afterwards tokens are refreshed silently from the persisted token cache.
/// </summary>
public sealed class OneDriveTokenProvider
{
    private readonly OneDriveOptions _options;
    private readonly ILogger<OneDriveTokenProvider> _logger;
    private readonly CancellationToken _stopping;
    private readonly Lazy<Task<IPublicClientApplication>> _app;
    private readonly Lock _signInLock = new();
    private Task<AuthenticationResult>? _signInTask;

    public OneDriveTokenProvider(
        IOptions<OneDriveOptions> options,
        ILogger<OneDriveTokenProvider> logger,
        IHostApplicationLifetime lifetime)
    {
        _options = options.Value;
        _logger = logger;
        _stopping = lifetime.ApplicationStopping;
        _app = new Lazy<Task<IPublicClientApplication>>(CreateApplicationAsync);
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var app = await _app.Value;
        var account = (await app.GetAccountsAsync()).FirstOrDefault();

        if (account is not null)
        {
            try
            {
                var result = await app.AcquireTokenSilent(_options.Scopes, account).ExecuteAsync(cancellationToken);
                return result.AccessToken;
            }
            catch (MsalUiRequiredException ex)
            {
                _logger.LogWarning(ex, "Cached OneDrive credentials are no longer valid; interactive sign-in is required.");
            }
        }

        var signInResult = await GetOrStartSignIn(app).WaitAsync(cancellationToken);
        return signInResult.AccessToken;
    }

    /// <summary>Ensures a signed-in account exists, starting the device code flow if needed.</summary>
    public async Task EnsureSignedInAsync(CancellationToken cancellationToken)
        => await GetAccessTokenAsync(cancellationToken);

    private Task<AuthenticationResult> GetOrStartSignIn(IPublicClientApplication app)
    {
        lock (_signInLock)
        {
            if (_signInTask is null || _signInTask.IsFaulted || _signInTask.IsCanceled)
            {
                // Not tied to any single request so that an aborted request doesn't cancel a sign-in in progress.
                _signInTask = app
                    .AcquireTokenWithDeviceCode(_options.Scopes, code =>
                    {
                        _logger.LogWarning("OneDrive sign-in required: {Message}", code.Message);
                        return Task.CompletedTask;
                    })
                    .ExecuteAsync(_stopping);
            }

            return _signInTask;
        }
    }

    private async Task<IPublicClientApplication> CreateApplicationAsync()
    {
        var app = PublicClientApplicationBuilder
            .Create(_options.ClientId)
            .WithAuthority($"https://login.microsoftonline.com/{_options.TenantId}")
            .WithDefaultRedirectUri()
            .Build();

        var cacheFile = Path.GetFullPath(_options.TokenCacheFile);
        var cacheDir = Path.GetDirectoryName(cacheFile)!;
        Directory.CreateDirectory(cacheDir);

        var storage = new StorageCreationPropertiesBuilder(Path.GetFileName(cacheFile), cacheDir)
            .WithMacKeyChain("PhotoApi", "MsalTokenCache")
            .WithLinuxUnprotectedFile()
            .Build();

        var cacheHelper = await MsalCacheHelper.CreateAsync(storage);
        cacheHelper.RegisterCache(app.UserTokenCache);
        return app;
    }
}
