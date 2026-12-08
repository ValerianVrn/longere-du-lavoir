using System.Globalization;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Longere.Api.Services;

/// <summary>Collects field errors in the shape of ValidationProblemDetails.</summary>
public sealed partial class Validation
{
    private readonly Dictionary<string, List<string>> errors = [];

    public bool IsValid => errors.Count == 0;

    public IDictionary<string, string[]> Errors => errors.ToDictionary(e => e.Key, e => e.Value.ToArray());

    public void Add(string field, string message)
    {
        if (!errors.TryGetValue(field, out var list))
        {
            errors[field] = list = [];
        }

        list.Add(message);
    }

    public void Required(string field, string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Add(field, "Champ obligatoire.");
        }
        else if (value.Length > maxLength)
        {
            Add(field, $"{maxLength} caractères au plus.");
        }
    }

    public void Optional(string field, string? value, int maxLength)
    {
        if (value is not null && value.Length > maxLength)
        {
            Add(field, $"{maxLength} caractères au plus.");
        }
    }

    public void Range(string field, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            Add(field, $"Entre {min} et {max}.");
        }
    }

    public void Email(string field, string? value)
    {
        Required(field, value, 200);
        if (!string.IsNullOrWhiteSpace(value) && !IsEmail(value))
        {
            Add(field, "Adresse e-mail invalide.");
        }
    }

    public void Phone(string field, string? value)
    {
        Required(field, value, 30);
        if (!string.IsNullOrWhiteSpace(value) && !PhoneRegex().IsMatch(value))
        {
            Add(field, "Numéro de téléphone invalide.");
        }
    }

    public void Language(string field, string? value)
    {
        if (value is not ("fr" or "en"))
        {
            Add(field, "fr ou en.");
        }
    }

    public DateOnly? Date(string field, string? value)
    {
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        Add(field, "Date au format AAAA-MM-JJ.");
        return null;
    }

    private static bool IsEmail(string value)
    {
        try
        {
            var address = new MailAddress(value);
            return address.Address == value.Trim() && value.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"^\+?[0-9 .\-()]{6,30}$")]
    private static partial Regex PhoneRegex();
}
