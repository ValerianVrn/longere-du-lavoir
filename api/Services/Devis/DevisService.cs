using System.Globalization;
using Longere.Api.Services.Mail;

namespace Longere.Api.Services.Devis;

public sealed class DevisRequest
{
    public string? Date { get; init; }
    public int Nombre { get; init; }
    public string? Message { get; init; }
    public string? Nom { get; init; }
    public string? Telephone { get; init; }
    public string? Email { get; init; }
    public string? Langue { get; init; }
    /// <summary>Honeypot: hidden from people, filled by bots.</summary>
    public string? Website { get; init; }
}

public enum DevisOutcome
{
    Sent,
    Ignored,
}

/// <summary>Group quote request (P7): validated, then emailed to the merchant. Nothing is stored.</summary>
public sealed class DevisService(IEmailSender mail, MailOptions options, TimeProvider clock)
{
    public Validation Validate(DevisRequest r)
    {
        var v = new Validation();
        var date = v.Date("date", r.Date);
        if (date is { } d && d < ParisTime.Today(clock))
        {
            v.Add("date", "La date est passée.");
        }

        v.Range("nombre", r.Nombre, 1, 200);
        v.Required("message", r.Message, 2000);
        v.Required("nom", r.Nom, 100);
        v.Phone("telephone", r.Telephone);
        v.Email("email", r.Email);
        v.Language("langue", r.Langue);
        return v;
    }

    /// <summary>Sends the request to the merchant. Call <see cref="Validate"/> first.</summary>
    public async Task<DevisOutcome> SendAsync(DevisRequest r, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(r.Website))
        {
            return DevisOutcome.Ignored;
        }

        var date = DateOnly.ParseExact(r.Date!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var text = $"""
            Nouvelle demande de devis pour un groupe.

            Date souhaitée : {date.ToString("dddd d MMMM yyyy", Fr)}
            Nombre de personnes : {r.Nombre}
            Nom : {r.Nom!.Trim()}
            Téléphone : {r.Telephone!.Trim()}
            E-mail : {r.Email!.Trim()}
            Langue : {(r.Langue == "en" ? "anglais" : "français")}

            Message :
            {r.Message!.Trim()}

            Répondez directement à cet e-mail pour écrire au client.
            """;

        await mail.SendAsync(
            new EmailMessage(
                new EmailAddress(options.MerchantEmail),
                $"Demande de devis : {r.Nombre} personnes le {date.ToString("d MMMM", Fr)}",
                text,
                new EmailAddress(r.Email.Trim(), r.Nom.Trim())),
            ct);
        return DevisOutcome.Sent;
    }

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
}
