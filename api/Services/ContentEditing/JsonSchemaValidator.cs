using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Longere.Api.Services.ContentEditing;

/// <summary>
/// Checks content against the JSON Schemas Zod emits (backlog J2): type, properties, required, additionalProperties,
/// items, minItems/maxItems, enum, const, anyOf, minimum/maximum (and exclusive), multipleOf, minLength/maxLength,
/// pattern and format (date, time, uri, email). Errors are French messages keyed by field path ("jours[1].services[0].debut"),
/// in the shape of the other routes' ValidationProblemDetails. Zod `refine` rules are not in the schema: the build checks them.
/// </summary>
public static class JsonSchemaValidator
{
    /// <summary>Key of errors about the whole content (no field path).</summary>
    public const string Root = "contenu";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly ConcurrentDictionary<string, Regex> Patterns = new();

    public static IDictionary<string, string[]> Validate(JsonElement schema, JsonNode? value)
    {
        var errors = new Validation();
        Check(schema, value, "", errors);
        return errors.Errors;
    }

    private static void Check(JsonElement s, JsonNode? v, string path, Validation errors)
    {
        var key = path.Length == 0 ? Root : path;
        if (s.TryGetProperty("anyOf", out var anyOf))
        {
            CheckAnyOf(anyOf, v, path, errors);
            return;
        }

        if (v is null)
        {
            errors.Add(key, "Champ obligatoire.");
            return;
        }

        if (s.TryGetProperty("const", out var constant) && !JsonNode.DeepEquals(v, JsonNode.Parse(constant.GetRawText())))
        {
            errors.Add(key, "Valeur non autorisée.");
            return;
        }

        if (s.TryGetProperty("enum", out var values) && !values.EnumerateArray().Any(e => JsonNode.DeepEquals(v, JsonNode.Parse(e.GetRawText()))))
        {
            errors.Add(key, "Valeur non autorisée.");
            return;
        }

        switch (s.TryGetProperty("type", out var type) ? type.GetString() : null)
        {
            case "object":
                CheckObject(s, v, path, errors);
                break;
            case "array":
                CheckArray(s, v, path, errors);
                break;
            case "string":
                CheckString(s, v, key, errors);
                break;
            case "number":
            case "integer":
                CheckNumber(s, v, key, type.GetString() == "integer", errors);
                break;
            case "boolean":
                if (v.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False))
                {
                    errors.Add(key, "Oui ou non attendu.");
                }

                break;
        }
    }

    /// <summary>Valid when one option is; otherwise reports the first option that isn't a constant ("" | url → the url's error).</summary>
    private static void CheckAnyOf(JsonElement options, JsonNode? v, string path, Validation errors)
    {
        Validation? reported = null;
        foreach (var option in options.EnumerateArray())
        {
            var attempt = new Validation();
            Check(option, v, path, attempt);
            if (attempt.IsValid)
            {
                return;
            }

            if (reported is null || (!option.TryGetProperty("const", out _) && reported.IsConstantFailure))
            {
                reported = attempt;
                reported.IsConstantFailure = option.TryGetProperty("const", out _);
            }
        }

        foreach (var (field, messages) in reported!.Errors)
        {
            foreach (var message in messages)
            {
                errors.Add(field, message);
            }
        }
    }

    private static void CheckObject(JsonElement s, JsonNode v, string path, Validation errors)
    {
        if (v is not JsonObject o)
        {
            errors.Add(path.Length == 0 ? Root : path, "Objet attendu.");
            return;
        }

        var hasProps = s.TryGetProperty("properties", out var props);
        if (s.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray().Select(r => r.GetString()!))
            {
                if (o[name] is null)
                {
                    errors.Add(Join(path, name), "Champ obligatoire.");
                }
            }
        }

        var closed = s.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False;
        foreach (var (name, child) in o)
        {
            if (hasProps && props.TryGetProperty(name, out var childSchema))
            {
                // A null required field is already reported; no content type allows null anyway.
                if (child is not null || !IsRequired(s, name))
                {
                    Check(childSchema, child, Join(path, name), errors);
                }
            }
            else if (closed)
            {
                errors.Add(Join(path, name), "Champ inconnu.");
            }
        }
    }

    private static bool IsRequired(JsonElement s, string name) =>
        s.TryGetProperty("required", out var required) && required.EnumerateArray().Any(r => r.GetString() == name);

    private static void CheckArray(JsonElement s, JsonNode v, string path, Validation errors)
    {
        var key = path.Length == 0 ? Root : path;
        if (v is not JsonArray a)
        {
            errors.Add(key, "Liste attendue.");
            return;
        }

        if (s.TryGetProperty("minItems", out var min) && a.Count < min.GetInt32())
        {
            errors.Add(key, $"Au moins {Plural(min.GetInt32(), "élément")}.");
        }

        if (s.TryGetProperty("maxItems", out var max) && a.Count > max.GetInt32())
        {
            errors.Add(key, $"{Plural(max.GetInt32(), "élément")} au plus.");
        }

        if (s.TryGetProperty("items", out var items))
        {
            for (var i = 0; i < a.Count; i++)
            {
                Check(items, a[i], $"{path}[{i}]", errors);
            }
        }
    }

    private static void CheckString(JsonElement s, JsonNode v, string key, Validation errors)
    {
        if (v.GetValueKind() != JsonValueKind.String)
        {
            errors.Add(key, "Texte attendu.");
            return;
        }

        var text = v.GetValue<string>();
        var length = text.EnumerateRunes().Count();
        if (s.TryGetProperty("minLength", out var min) && length < min.GetInt32())
        {
            errors.Add(key, length == 0 ? "Champ obligatoire." : $"Au moins {Plural(min.GetInt32(), "caractère")}.");
            return;
        }

        if (s.TryGetProperty("maxLength", out var max) && length > max.GetInt32())
        {
            errors.Add(key, $"{Plural(max.GetInt32(), "caractère")} au plus.");
        }

        if (s.TryGetProperty("format", out var format) && FormatError(format.GetString(), text) is { } formatError)
        {
            errors.Add(key, formatError);
        }
        else if (s.TryGetProperty("pattern", out var pattern) && !Pattern(pattern.GetString()!).IsMatch(text))
        {
            errors.Add(key, text.Length == 0 ? "Champ obligatoire." : "Format invalide.");
        }
    }

    private static string? FormatError(string? format, string text) => format switch
    {
        "date" => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "Date invalide.",
        "time" => TimeOnly.TryParseExact(text, ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "Heure invalide.",
        "uri" => Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.Host.Length > 0 ? null : "Adresse web invalide.",
        "email" => IsEmail(text) ? null : "Adresse e-mail invalide.",
        _ => null,
    };

    private static void CheckNumber(JsonElement s, JsonNode v, string key, bool integer, Validation errors)
    {
        if (v.GetValueKind() != JsonValueKind.Number)
        {
            errors.Add(key, "Nombre attendu.");
            return;
        }

        // From the JSON text: the node may hold a parsed element or a CLR number (int, double).
        if (!decimal.TryParse(v.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
        {
            errors.Add(key, "Nombre trop grand.");
            return;
        }

        if (integer && d != decimal.Truncate(d))
        {
            errors.Add(key, "Nombre entier attendu.");
            return;
        }

        if (s.TryGetProperty("minimum", out var min) && d < min.GetDecimal())
        {
            errors.Add(key, $"Au moins {Number(min)}.");
        }

        if (s.TryGetProperty("exclusiveMinimum", out var xmin) && d <= xmin.GetDecimal())
        {
            errors.Add(key, $"Plus de {Number(xmin)}.");
        }

        if (s.TryGetProperty("maximum", out var max) && d > max.GetDecimal())
        {
            errors.Add(key, $"{Number(max)} au plus.");
        }

        if (s.TryGetProperty("exclusiveMaximum", out var xmax) && d >= xmax.GetDecimal())
        {
            errors.Add(key, $"Moins de {Number(xmax)}.");
        }

        if (s.TryGetProperty("multipleOf", out var step) && step.GetDecimal() != 0 && d % step.GetDecimal() != 0)
        {
            errors.Add(key, step.GetDecimal() == 0.01m ? "Deux décimales au plus." : $"Multiple de {Number(step)} attendu.");
        }
    }

    private static string Number(JsonElement e) => e.GetDecimal().ToString(Fr);

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    private static string Join(string path, string name) => path.Length == 0 ? name : $"{path}.{name}";

    /// <summary>JavaScript patterns (Zod's): ECMAScript mode keeps \d and \w ASCII; patterns it can't parse fall back to .NET syntax.</summary>
    private static Regex Pattern(string pattern) => Patterns.GetOrAdd(pattern, p =>
    {
        try
        {
            return new Regex(p, RegexOptions.ECMAScript, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException)
        {
            return new Regex(p, RegexOptions.None, TimeSpan.FromSeconds(1));
        }
    });

    private static bool IsEmail(string value)
    {
        try
        {
            var address = new MailAddress(value);
            return address.Address == value && value[(value.IndexOf('@', StringComparison.Ordinal) + 1)..].Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Field errors plus whether they come from a constant option of an anyOf.</summary>
    private sealed class Validation
    {
        private readonly Services.Validation inner = new();

        public bool IsValid => inner.IsValid;

        public bool IsConstantFailure { get; set; }

        public IDictionary<string, string[]> Errors => inner.Errors;

        public void Add(string field, string message) => inner.Add(field, message);
    }
}
