using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SmartOrderSystem.Helpers;

public static class PromoUnsubscribeToken
{
    public static string Create(int customerId, string secret)
    {
        var hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(customerId.ToString(CultureInfo.InvariantCulture)));
        return Convert.ToBase64String(hash)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static bool Verify(int customerId, string? token, string secret)
    {
        if (string.IsNullOrEmpty(token) ||
            token.Length != 43 ||
            token.Any(character =>
                !(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')))
            return false;

        var expectedToken = Create(customerId, secret);
        var expected = Convert.FromBase64String(
            expectedToken.Replace('-', '+').Replace('_', '/') +
            new string('=', (4 - expectedToken.Length % 4) % 4));

        byte[] supplied;
        try
        {
            supplied = Convert.FromBase64String(
                token.Replace('-', '+').Replace('_', '/') +
                new string('=', (4 - token.Length % 4) % 4));
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expected, supplied);
    }
}
