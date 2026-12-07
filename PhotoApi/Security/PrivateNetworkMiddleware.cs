using System.Net;
using System.Net.Sockets;

namespace PhotoApi.Security;

/// <summary>Restricts endpoints without AllowPublic metadata to RFC1918 clients.</summary>
public sealed class PrivateNetworkMiddleware(RequestDelegate next, ILogger<PrivateNetworkMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<AllowPublicAttribute>() is not null || IsRfc1918(context.Connection.RemoteIpAddress))
        {
            await next(context);
            return;
        }

        logger.LogWarning("Blocked non-private client {RemoteAddress} from accessing {Path}.", context.Connection.RemoteIpAddress, context.Request.Path);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
    }

    private static bool IsRfc1918(IPAddress? address)
    {
        if (address is null) return false;

        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 ||
               (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168);
    }
}
