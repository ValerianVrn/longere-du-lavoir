using System.Globalization;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Content;
using Microsoft.Extensions.Logging;

namespace Longere.Api.Services.Mail;

/// <summary>
/// Transactional emails: to the customer in the language of the request (P9), to the merchant in French.
/// A failed email never fails the booking: it is logged with the booking id only.
/// </summary>
public sealed class Notifier(IEmailSender mail, MailOptions options, IContentCatalog content, ILogger<Notifier> logger)
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");

    public async Task BookingReceivedAsync(Booking b, CancellationToken ct)
    {
        await SafeSendAsync(b, ToClient(b, ClientSubject(b, b.Statut), ClientText(b, b.Statut)), ct);
        await SafeSendAsync(b, ToMerchant(b), ct);
    }

    public Task StatusChangedAsync(Booking b, CancellationToken ct) =>
        SafeSendAsync(b, ToClient(b, ClientSubject(b, b.Statut), ClientText(b, b.Statut)), ct);

    /// <summary>Payment confirmed: customer and merchant.</summary>
    public async Task PaidAsync(Booking b, CancellationToken ct)
    {
        await SafeSendAsync(b, ToClient(b, ClientSubject(b, b.Statut), ClientText(b, b.Statut)), ct);
        await SafeSendAsync(b, ToMerchant(b), ct);
    }

    /// <summary>Quote request (P7, D2): to the merchant only, who answers by replying to the email.</summary>
    public Task QuoteRequestedAsync(Booking b, CancellationToken ct)
    {
        var date = ParisTime.ToParis(b.Debut);
        var text = $"""
            Une demande de devis pour un groupe vous attend.

            Date souhaitée : {date.ToString("dddd d MMMM yyyy", Fr)}
            Nombre de personnes : {b.Quantite}
            Nom : {b.Client.Nom}
            Téléphone : {b.Client.Telephone}
            E-mail : {b.Client.Email}
            Langue : {(b.Client.Langue == "en" ? "anglais" : "français")}

            Message :
            {b.Note}

            Répondez directement à cet e-mail pour écrire au client, puis marquez la demande comme traitée dans l'espace commerçant : {options.SiteUrl.TrimEnd('/')}/admin

            Réf. {b.Id}
            """;
        return SafeSendAsync(
            b,
            new EmailMessage(
                new EmailAddress(options.MerchantEmail),
                $"Demande de devis : {b.Quantite} personnes le {date.ToString("d MMMM", Fr)}",
                text,
                new EmailAddress(b.Client.Email, b.Client.Nom)),
            ct);
    }

    private async Task SafeSendAsync(Booking b, EmailMessage message, CancellationToken ct)
    {
        try
        {
            await mail.SendAsync(message, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Email for booking {BookingId} failed: {Error}", b.Id, ex.Message);
        }
    }

    private EmailMessage ToClient(Booking b, string subject, string text) =>
        new(new EmailAddress(b.Client.Email, b.Client.Nom), subject, text, new EmailAddress(content.Site.Email, content.Site.Nom));

    private bool English(Booking b) => b.Client.Langue == "en";

    public string Summary(Booking b, bool english)
    {
        var culture = english ? En : Fr;
        var start = ParisTime.ToParis(b.Debut);
        var day = start.ToString("dddd d MMMM", culture);
        var time = english ? start.ToString("HH:mm", culture) : start.ToString("H' h 'mm", culture).Replace(" h 00", " h", StringComparison.Ordinal);
        switch (b.Type)
        {
            case BookingType.Table:
                return english
                    ? $"Table for {b.Quantite} on {day} at {time}"
                    : $"Table pour {b.Quantite} le {day} à {time}";
            case BookingType.Chambre:
                var room = content.Chambres.FirstOrDefault(c => c.Id == b.RessourceId);
                var name = room is null ? b.RessourceId : (english ? room.TitreEn : room.TitreFr);
                var end = ParisTime.ToParis(b.Fin).ToString("dddd d MMMM", culture);
                var nights = (DateOnly.FromDateTime(ParisTime.ToParis(b.Fin)).DayNumber - DateOnly.FromDateTime(start).DayNumber);
                var guests = english
                    ? (b.Quantite > 1 ? $"{b.Quantite} guests" : "1 guest")
                    : (b.Quantite > 1 ? $"{b.Quantite} personnes" : "1 personne");
                return english
                    ? $"{name} room, {guests}, {nights} night(s), from {day} to {end}"
                    : $"Chambre {name}, {guests}, {nights} nuit(s), du {day} au {end}";
            case BookingType.Evenement:
                var ev = content.Evenements.FirstOrDefault(e => e.Id == b.RessourceId);
                var title = ev is null ? b.RessourceId : (english ? ev.TitreEn : ev.TitreFr);
                return english
                    ? $"{title}, {b.Quantite} seat(s), {day} at {time}"
                    : $"{title}, {b.Quantite} place(s), le {day} à {time}";
            case BookingType.Panier:
                var lines = string.Join(", ", b.Options.Select(l => $"{LineLabel(l, english)} ×{l.Quantite}"));
                return english
                    ? $"Basket for collection on {day} at {time}: {lines}"
                    : $"Panier à retirer le {day} à {time} : {lines}";
            default:
                return $"{day} {time}";
        }
    }

    /// <summary>Basket lines are stored with French labels (for the merchant); the customer gets them in their language.</summary>
    private string LineLabel(BookingLine l, bool english)
    {
        var product = content.Paniers.FirstOrDefault(p => p.Id == l.ProduitId);
        if (!english || product is null)
        {
            return l.Libelle;
        }

        return l.Option is { } o && o >= 0 && o < product.Options.Count ? $"{product.TitreEn} ({product.Options[o].NomEn})" : product.TitreEn;
    }

    private string ClientSubject(Booking b, string statut)
    {
        var en = English(b);
        var site = content.Site.Nom;
        return statut switch
        {
            BookingStatus.Demandee => en ? $"Request received · {site}" : $"Demande reçue · {site}",
            BookingStatus.Confirmee => en ? $"Confirmed · {site}" : $"C'est confirmé · {site}",
            BookingStatus.Refusee => en ? $"We can't welcome you this time · {site}" : $"Nous ne pouvons pas vous accueillir · {site}",
            BookingStatus.Annulee => en ? $"Booking cancelled · {site}" : $"Réservation annulée · {site}",
            _ => site,
        };
    }

    private string ClientText(Booking b, string statut)
    {
        var en = English(b);
        var summary = Summary(b, en);
        var phone = content.Site.Telephone;
        var paid = b.MontantCentimes > 0
            ? (en ? $"\nPaid online: {Euros(b.MontantCentimes, true)}." : $"\nPayé en ligne : {Euros(b.MontantCentimes, false)}.")
            : string.Empty;
        var body = statut switch
        {
            BookingStatus.Demandee => en
                ? $"We have received your request:\n{summary}\n\nThe restaurant will confirm by email, usually within the hour."
                : $"Nous avons bien reçu votre demande :\n{summary}\n\nLe restaurant vous confirme par e-mail, en général dans l'heure.",
            BookingStatus.Confirmee when b.Type == BookingType.Chambre => en
                ? $"Your stay is confirmed:\n{summary}\nDeposit paid online: {Euros(b.MontantCentimes, true)}. Balance to pay on site: {Euros(StayTotal(b) - b.MontantCentimes, true)}.\n{StayTimes(true)}\n\nCancellation: the deposit is refunded if you cancel 7 days or more before arrival.\n\nSee you soon!"
                : $"Votre séjour est confirmé :\n{summary}\nAcompte payé en ligne : {Euros(b.MontantCentimes, false)}. Solde à régler sur place : {Euros(StayTotal(b) - b.MontantCentimes, false)}.\n{StayTimes(false)}\n\nAnnulation : l'acompte est remboursé si vous annulez 7 jours ou plus avant l'arrivée.\n\nÀ bientôt !",
            BookingStatus.Confirmee when b.Type == BookingType.Panier => en
                ? $"Your order is paid and confirmed:\n{summary}{paid}\n\nCollect it at the longère, at the time you chose. See you soon!"
                : $"Votre commande est payée et confirmée :\n{summary}{paid}\n\nÀ retirer à la longère au créneau choisi. À bientôt !",
            BookingStatus.Confirmee => en
                ? $"Your booking is confirmed:\n{summary}{paid}\n\nSee you soon!"
                : $"Votre réservation est confirmée :\n{summary}{paid}\n\nÀ bientôt !",
            BookingStatus.Refusee => en
                ? $"We are sorry, we cannot accept your request:\n{summary}\n\nCall us to find another time."
                : $"Nous sommes désolés, nous ne pouvons pas accepter votre demande :\n{summary}\n\nAppelez-nous pour trouver un autre moment.",
            BookingStatus.Annulee => en
                ? $"Your booking has been cancelled:\n{summary}"
                : $"Votre réservation est annulée :\n{summary}",
            _ => summary,
        };
        var hello = en ? $"Hello {b.Client.Nom}," : $"Bonjour {b.Client.Nom},";
        var footer = en
            ? $"To change anything, call us on {phone} or reply to this email.\n\n{content.Site.Nom}"
            : $"Pour toute modification, appelez-nous au {phone} ou répondez à cet e-mail.\n\n{content.Site.Nom}";
        return $"{hello}\n\n{body}\n\n{footer}\n\nRéf. {b.Id}";
    }

    private EmailMessage ToMerchant(Booking b)
    {
        var kind = b.Type switch
        {
            BookingType.Table => "Nouvelle demande de table",
            BookingType.Chambre => "Réservation de chambre payée",
            BookingType.Panier => "Panier payé à préparer",
            BookingType.Evenement => b.Statut == BookingStatus.Demandee ? "Nouvelle demande pour une soirée" : "Places de soirée payées",
            _ => "Nouvelle demande",
        };
        var extras = new List<string>();
        if (b.DemandesParticulieres.Count > 0)
        {
            extras.Add("Demandes particulières : " + string.Join(", ", b.DemandesParticulieres.Select(SpecialRequestLabel)));
        }

        if (!string.IsNullOrWhiteSpace(b.Note))
        {
            extras.Add($"Note du client : « {b.Note} »");
        }

        if (b.Type == BookingType.Chambre)
        {
            extras.Add($"Acompte payé en ligne : {Euros(b.MontantCentimes, false)} · solde à encaisser sur place : {Euros(StayTotal(b) - b.MontantCentimes, false)}");
        }
        else if (b.MontantCentimes > 0)
        {
            extras.Add($"Payé en ligne : {Euros(b.MontantCentimes, false)}");
        }

        var action = b.Statut == BookingStatus.Demandee ? "\nÀ accepter ou refuser dans l'espace commerçant : " + options.SiteUrl.TrimEnd('/') + "/admin" : string.Empty;
        var text = $"""
            {kind}.

            {Summary(b, false)}
            Client : {b.Client.Nom} · {b.Client.Telephone} · {b.Client.Email} ({(b.Client.Langue == "en" ? "anglais" : "français")})
            {string.Join("\n", extras)}
            {action}

            Réf. {b.Id}
            """;
        return new EmailMessage(new EmailAddress(options.MerchantEmail), $"{kind} : {Summary(b, false)}", text, new EmailAddress(b.Client.Email, b.Client.Nom));
    }

    /// <summary>Check-in and check-out times from the content (D7).</summary>
    private string StayTimes(bool english)
    {
        var times = content.Horaires.Chambres;
        return english
            ? $"Check-in from {times.Arrivee}, check-out by {times.Depart}."
            : $"Arrivée à partir de {FrenchHour(times.Arrivee)}, départ avant {FrenchHour(times.Depart)}.";
    }

    /// <summary>"16:00" → "16 h", "15:30" → "15 h 30".</summary>
    private static string FrenchHour(string hhmm)
    {
        var (h, m) = (int.Parse(hhmm[..2], CultureInfo.InvariantCulture), hhmm[3..]);
        return m == "00" ? $"{h} h" : $"{h} h {m}";
    }

    /// <summary>Full price of a stay (nights × price per night), stored as its line; the amount paid online is the deposit.</summary>
    public static long StayTotal(Booking b) => b.Options.Sum(l => l.PrixUnitaireCentimes * l.Quantite);

    public static string SpecialRequestLabel(string tag) => tag switch
    {
        "chaise-haute" => "chaise haute",
        "poussette" => "poussette",
        "fauteuil-roulant" => "fauteuil roulant",
        _ => tag,
    };

    public static string Euros(long cents, bool english)
    {
        var amount = (cents / 100m).ToString(cents % 100 == 0 ? "0" : "0.00", english ? En : Fr);
        return english ? $"€{amount}" : $"{amount} €";
    }
}
