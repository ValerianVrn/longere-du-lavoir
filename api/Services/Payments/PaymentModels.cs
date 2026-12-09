namespace Longere.Api.Services.Payments;

public sealed record CheckoutLine(string Libelle, long PrixUnitaireCentimes, int Quantite);

/// <summary>What the server decided to charge. Amounts come from the content, never from the request.</summary>
public sealed record CheckoutRequest(
    string TenantId,
    string BookingId,
    IReadOnlyList<CheckoutLine> Lignes,
    string Langue,
    string Email,
    string SuccessUrl,
    string CancelUrl,
    DateTimeOffset ExpiresAt);

public sealed record CheckoutSession(string Id, string Url);

/// <summary>Stripe Checkout behind an interface: Stripe.net in production, a fake in tests and local runs without keys.</summary>
public interface IPaymentGateway
{
    Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct);
}

/// <summary>The parts of a Stripe Checkout event the API acts on.</summary>
public sealed record PaymentEvent(
    string EventId,
    string Type,
    string SessionId,
    string? TenantId,
    string? BookingId,
    string? PaymentStatus,
    long? AmountTotal);

public static class PaymentEventTypes
{
    public const string Completed = "checkout.session.completed";
    public const string Expired = "checkout.session.expired";
}

public sealed class InvalidSignatureException(string message) : Exception(message);

/// <summary>Checks the Stripe-Signature header and extracts the event. Throws <see cref="InvalidSignatureException"/>.</summary>
public interface IPaymentEventParser
{
    PaymentEvent Parse(string payload, string? signatureHeader);
}

public sealed class PaymentOptions
{
    public string? SecretKey { get; init; }
    public string? WebhookSecret { get; init; }
    /// <summary>Stripe's minimum is 30 minutes; places stay held until the session expires.</summary>
    public TimeSpan SessionLifetime { get; init; } = TimeSpan.FromMinutes(30);
}
