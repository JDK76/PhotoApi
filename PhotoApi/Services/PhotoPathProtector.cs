using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace PhotoApi.Services;

/// <summary>Protects normalized paths with authenticated encryption for use in URLs.</summary>
public sealed class PhotoPathProtector(IDataProtectionProvider provider)
{
    public const int MaxTokenLength = 4096;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly IDataProtector _protector = provider.CreateProtector("PhotoApi.PhotoPath.v1");

    public string Protect(string relativePath) =>
        WebEncoders.Base64UrlEncode(_protector.Protect(StrictUtf8.GetBytes(relativePath)));

    public bool TryUnprotect(string token, out string? relativePath)
    {
        relativePath = null;
        if (token.Length is 0 or > MaxTokenLength ||
            !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return false;

        try
        {
            var protectedBytes = WebEncoders.Base64UrlDecode(token);
            relativePath = StrictUtf8.GetString(_protector.Unprotect(protectedBytes));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
