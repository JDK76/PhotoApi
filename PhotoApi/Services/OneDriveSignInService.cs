namespace PhotoApi.Services;

/// <summary>Triggers OneDrive sign-in at startup so the device code prompt appears without waiting for the first request.</summary>
public sealed class OneDriveSignInService(OneDriveTokenProvider tokenProvider, ILogger<OneDriveSignInService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await tokenProvider.EnsureSignedInAsync(stoppingToken);
            logger.LogInformation("Signed in to OneDrive.");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "OneDrive sign-in failed. It will be retried on the next photo request.");
        }
    }
}
