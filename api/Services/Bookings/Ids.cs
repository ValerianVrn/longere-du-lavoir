using System.Security.Cryptography;

namespace Longere.Api.Services.Bookings;

public static class Ids
{
    private const string Alphabet = "0123456789abcdefghjkmnpqrstvwxyz";

    /// <summary>Random, URL-safe id such as "res_7k2m9q4x1t8w": unguessable, no personal data.</summary>
    public static string New(string prefix = "res")
    {
        Span<byte> bytes = stackalloc byte[12];
        RandomNumberGenerator.Fill(bytes);
        Span<char> chars = stackalloc char[12];
        for (var i = 0; i < bytes.Length; i++)
        {
            chars[i] = Alphabet[bytes[i] % Alphabet.Length];
        }

        return $"{prefix}_{new string(chars)}";
    }
}
