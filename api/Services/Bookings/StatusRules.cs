namespace Longere.Api.Services.Bookings;

/// <summary>
/// Allowed status changes. demandee → confirmee | refusee ; confirmee → annulee ; quote requests nouvelle ⇄ traitee.
/// Paid items: en_attente_paiement → confirmee | expiree, only through the Stripe webhook.
/// </summary>
public static class StatusRules
{
    private static readonly Dictionary<string, string[]> ByMerchant = new()
    {
        [BookingStatus.Demandee] = [BookingStatus.Confirmee, BookingStatus.Refusee],
        [BookingStatus.Confirmee] = [BookingStatus.Annulee],
        [BookingStatus.Nouvelle] = [BookingStatus.Traitee],
        // "Remettre à traiter" (backlog H). Only quote requests have these two statuses.
        [BookingStatus.Traitee] = [BookingStatus.Nouvelle],
    };

    private static readonly Dictionary<string, string[]> ByPayment = new()
    {
        [BookingStatus.EnAttentePaiement] = [BookingStatus.Confirmee, BookingStatus.Expiree],
    };

    public static bool MerchantMay(string from, string to) => ByMerchant.TryGetValue(from, out var next) && next.Contains(to);

    public static bool PaymentMay(string from, string to) => ByPayment.TryGetValue(from, out var next) && next.Contains(to);

    /// <summary>Statuses that give the places back.</summary>
    public static bool Releases(string status) =>
        status is BookingStatus.Refusee or BookingStatus.Annulee or BookingStatus.Expiree;
}
