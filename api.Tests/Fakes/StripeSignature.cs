using System.Security.Cryptography;
using System.Text;

namespace Longere.Api.Tests.Fakes;

/// <summary>Computes Stripe-Signature headers like Stripe does (HMAC-SHA256 of "timestamp.payload"), with a test secret.</summary>
public static class StripeSignature
{
    public const string Secret = "whsec_test_secret_for_unit_tests";

    public static string Header(string payload, string secret = Secret, DateTimeOffset? at = null)
    {
        var timestamp = (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));
        return $"t={timestamp},v1={Convert.ToHexStringLower(hash)}";
    }

    public static string SessionEvent(
        string type, string sessionId, string? bookingId, string tenantId = "demo", string paymentStatus = "paid", long amount = 0, string eventId = "evt_1") => $$"""
        {
          "id": "{{eventId}}",
          "object": "event",
          "api_version": "2025-11-17.clover",
          "created": 1765000000,
          "livemode": false,
          "type": "{{type}}",
          "data": {
            "object": {
              "id": "{{sessionId}}",
              "object": "checkout.session",
              "client_reference_id": {{(bookingId is null ? "null" : $"\"{bookingId}\"")}},
              "metadata": { "tenantId": "{{tenantId}}"{{(bookingId is null ? "" : $", \"bookingId\": \"{bookingId}\"")}} },
              "payment_status": "{{paymentStatus}}",
              "amount_total": {{amount}},
              "currency": "eur"
            }
          }
        }
        """;
}
