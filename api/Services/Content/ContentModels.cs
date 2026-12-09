namespace Longere.Api.Services.Content;

// C# view of the content files in web/src/content (JSON, snake_case). Field names follow the Zod
// schemas in web/src/content.config.ts; ContentCatalogTests parses every embedded file.

public sealed record SiteInfo(string Nom, string Telephone, string Email, string Adresse, string CodePostal, string Ville);

/// <param name="CouvertsMax">Most covers in one table booking; above, the customer asks for a quote (spec 15.1).</param>
public sealed record Horaires(IReadOnlyList<JourHoraires> Jours, IReadOnlyList<Fermeture> Fermetures, Retrait Retrait, HorairesChambres Chambres, int CouvertsMax);

/// <summary>Room check-in (from) and check-out (by) times in Paris, "HH:mm" (D7). Same for every room.</summary>
public sealed record HorairesChambres(string Arrivee, string Depart);

/// <summary>Takeaway pickup slots, shared by every basket (P5).</summary>
public sealed record Retrait(IReadOnlyList<string> Jours, string Debut, string Fin, int PasMinutes, int CommandesParCreneau);

public sealed record JourHoraires(string Jour, IReadOnlyList<ServiceHoraires> Services);

/// <param name="Capacite">Covers for the whole service (lunch or dinner), not per arrival slot (spec 15.1).</param>
public sealed record ServiceHoraires(string Service, string Debut, string Fin, string DerniereArrivee, int PasMinutes, int Capacite);

public sealed record Fermeture(string Date, string MotifFr, string MotifEn);

public sealed record Chambre(
    string Id, string TitreFr, string TitreEn, int Capacite, decimal PrixNuit, int AcomptePct);

/// <param name="Epuise">Sold out: shown struck through and refused by the server.</param>
public sealed record PanierOption(string NomFr, string NomEn, decimal Supplement, bool Epuise = false);

public sealed record Panier(
    string Id, string TitreFr, string TitreEn, decimal Prix, IReadOnlyList<PanierOption> Options, int DelaiCommandeH);

public sealed record Evenement(
    string Id, string TitreFr, string TitreEn, string Date, string Heure, int Places, decimal Prix);
