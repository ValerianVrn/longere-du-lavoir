using System.Text.Json;
using System.Text.Json.Nodes;
using Longere.Api.Services.Content;
using Longere.Api.Services.ContentEditing;

namespace Longere.Api.Tests;

/// <summary>The in-house JSON Schema validator of the content API (backlog J2): one test per keyword, then the real schemas.</summary>
public class JsonSchemaValidatorTests
{
    private static IDictionary<string, string[]> Check(string schema, string value) =>
        JsonSchemaValidator.Validate(JsonDocument.Parse(schema).RootElement, JsonNode.Parse(value));

    private static void Valid(string schema, string value) => Assert.Empty(Check(schema, value));

    private static void Invalid(string schema, string value, string path, string message)
    {
        var errors = Check(schema, value);
        Assert.True(errors.ContainsKey(path), $"No error at '{path}': {string.Join(", ", errors.Keys)}");
        Assert.Contains(message, errors[path]);
    }

    [Fact]
    public void Type_is_checked_for_each_kind()
    {
        Valid("""{"type":"string"}""", "\"a\"");
        Invalid("""{"type":"string"}""", "3", "contenu", "Texte attendu.");
        Valid("""{"type":"number"}""", "3.5");
        Invalid("""{"type":"number"}""", "\"3\"", "contenu", "Nombre attendu.");
        Valid("""{"type":"integer"}""", "3");
        Invalid("""{"type":"integer"}""", "3.5", "contenu", "Nombre entier attendu.");
        Valid("""{"type":"boolean"}""", "false");
        Invalid("""{"type":"boolean"}""", "\"non\"", "contenu", "Oui ou non attendu.");
        Valid("""{"type":"array"}""", "[]");
        Invalid("""{"type":"array"}""", "{}", "contenu", "Liste attendue.");
        Valid("""{"type":"object"}""", "{}");
        Invalid("""{"type":"object"}""", "[]", "contenu", "Objet attendu.");
        Invalid("""{"type":"string"}""", "null", "contenu", "Champ obligatoire.");
    }

    [Fact]
    public void Required_and_additional_properties_are_reported_per_field()
    {
        const string schema = """{"type":"object","properties":{"nom":{"type":"string"},"age":{"type":"integer"}},"required":["nom"],"additionalProperties":false}""";
        Valid(schema, """{"nom":"Yann"}""");
        Invalid(schema, """{"age":3}""", "nom", "Champ obligatoire.");
        Invalid(schema, """{"nom":"Yann","nom2":"x"}""", "nom2", "Champ inconnu.");
        Valid("""{"type":"object","properties":{}}""", """{"autre":1}""");
    }

    [Fact]
    public void Enum_and_const_accept_only_their_values()
    {
        Valid("""{"type":"string","enum":["midi","soir"]}""", "\"soir\"");
        Invalid("""{"type":"string","enum":["midi","soir"]}""", "\"nuit\"", "contenu", "Valeur non autorisée.");
        Valid("""{"type":"number","enum":[15,30]}""", "30");
        Invalid("""{"type":"number","enum":[15,30]}""", "20", "contenu", "Valeur non autorisée.");
        Valid("""{"type":"string","const":""}""", "\"\"");
        Invalid("""{"type":"string","const":""}""", "\"x\"", "contenu", "Valeur non autorisée.");
    }

    [Fact]
    public void Numbers_respect_minimum_maximum_exclusive_bounds_and_multiple_of()
    {
        Valid("""{"type":"number","minimum":1,"maximum":5}""", "5");
        Invalid("""{"type":"number","minimum":1}""", "0", "contenu", "Au moins 1.");
        Invalid("""{"type":"number","maximum":5}""", "6", "contenu", "5 au plus.");
        Invalid("""{"type":"number","exclusiveMinimum":0}""", "0", "contenu", "Plus de 0.");
        Invalid("""{"type":"number","exclusiveMaximum":10}""", "10", "contenu", "Moins de 10.");
        Valid("""{"type":"number","multipleOf":0.01}""", "12.5");
        Valid("""{"type":"number","multipleOf":0.01}""", "0.07");
        Invalid("""{"type":"number","multipleOf":0.01}""", "12.505", "contenu", "Deux décimales au plus.");
        Invalid("""{"type":"number","multipleOf":5}""", "12", "contenu", "Multiple de 5 attendu.");
    }

    [Fact]
    public void Strings_respect_lengths_pattern_and_formats()
    {
        Invalid("""{"type":"string","minLength":1}""", "\"\"", "contenu", "Champ obligatoire.");
        Invalid("""{"type":"string","minLength":3}""", "\"ab\"", "contenu", "Au moins 3 caractères.");
        Invalid("""{"type":"string","maxLength":3}""", "\"abcd\"", "contenu", "3 caractères au plus.");
        Valid("""{"type":"string","maxLength":2}""", "\"é😀\""); // Counted in characters, not UTF-16 units.
        Valid("""{"type":"string","pattern":"^([01]\\d|2[0-3]):[0-5]\\d$"}""", "\"19:30\"");
        Invalid("""{"type":"string","pattern":"^([01]\\d|2[0-3]):[0-5]\\d$"}""", "\"25:00\"", "contenu", "Format invalide.");
        Invalid("""{"type":"string","pattern":"^\\d+$"}""", "\"٣\"", "contenu", "Format invalide."); // \d is ASCII, as in JavaScript.
        Invalid("""{"type":"string","pattern":"^\\d+$"}""", "\"\"", "contenu", "Champ obligatoire."); // An empty date or time is missing, not malformed.
        Valid("""{"type":"string","format":"date"}""", "\"2026-02-28\"");
        Invalid("""{"type":"string","format":"date"}""", "\"2026-02-30\"", "contenu", "Date invalide.");
        Valid("""{"type":"string","format":"time"}""", "\"19:30\"");
        Invalid("""{"type":"string","format":"time"}""", "\"7h30\"", "contenu", "Heure invalide.");
        Valid("""{"type":"string","format":"uri"}""", "\"https://example.org/a\"");
        Invalid("""{"type":"string","format":"uri"}""", "\"example.org\"", "contenu", "Adresse web invalide.");
        Valid("""{"type":"string","format":"email"}""", "\"contact@example.org\"");
        Invalid("""{"type":"string","format":"email"}""", "\"contact@\"", "contenu", "Adresse e-mail invalide.");
    }

    [Fact]
    public void Arrays_check_their_size_and_every_item_with_its_index()
    {
        const string schema = """{"type":"array","minItems":1,"maxItems":2,"items":{"type":"object","properties":{"nom":{"type":"string","minLength":1}},"required":["nom"]}}""";
        Valid(schema, """[{"nom":"a"}]""");
        Invalid(schema, "[]", "contenu", "Au moins 1 élément.");
        Invalid(schema, """[{"nom":"a"},{"nom":"b"},{"nom":"c"}]""", "contenu", "2 éléments au plus.");
        Invalid(schema, """[{"nom":"a"},{"nom":""}]""", "[1].nom", "Champ obligatoire.");
    }

    [Fact]
    public void Any_of_passes_when_one_option_passes_and_reports_the_non_constant_option()
    {
        const string schema = """{"anyOf":[{"type":"string","const":""},{"type":"string","format":"uri"}]}""";
        Valid(schema, "\"\"");
        Valid(schema, "\"https://example.org\"");
        Invalid(schema, "\"pas une adresse\"", "contenu", "Adresse web invalide.");
    }

    [Fact]
    public void Nested_paths_use_dots_and_indexes()
    {
        var schemas = ContentSchemas.LoadEmbedded();
        var horaires = JsonNode.Parse(ContentCatalog.LoadEmbedded()["horaires.json"])!;
        horaires["jours"]![1]!["services"]![0]!["debut"] = "7h";
        horaires["jours"]![1]!["services"]![0]!["pas_minutes"] = 20;
        var errors = JsonSchemaValidator.Validate(schemas.Find("horaires")!.Schema, horaires);
        Assert.Equal(["Format invalide."], errors["jours[1].services[0].debut"]);
        Assert.Equal(["Valeur non autorisée."], errors["jours[1].services[0].pas_minutes"]);
    }

    [Fact]
    public void Every_content_file_of_the_site_is_valid_against_its_collection_schema()
    {
        var schemas = ContentSchemas.LoadEmbedded();
        var files = ContentCatalog.LoadEmbedded().Where(f => !f.Key.StartsWith("demo/", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(files);
        foreach (var (path, json) in files)
        {
            var collection = schemas.Collections.Single(c => ($"web/src/content/{path}").StartsWith(c.Chemin.TrimEnd('/') + (c.IsFolder ? "/" : ""), StringComparison.Ordinal)
                || $"web/src/content/{path}" == c.Chemin);
            var errors = JsonSchemaValidator.Validate(collection.Schema, JsonNode.Parse(json));
            Assert.True(errors.Count == 0, $"{path}: {string.Join("; ", errors.Select(e => $"{e.Key}: {string.Join(" ", e.Value)}"))}");
        }
    }
}
