using System.Text.Json;
using Json.Schema;

namespace DrinkingConfig;

/// <summary>The JSON Schemas in /schema, built into the tool.</summary>
public static class Schemas
{
    public const string SourceName = "source.schema.json";
    public const string WorldName = "drinking-world.schema.json";

    private static readonly Lazy<JsonSchema> SourceSchema = new(() => Load(SourceName));
    private static readonly Lazy<JsonSchema> WorldSchema = new(() => Load(WorldName));

    public static JsonSchema Source => SourceSchema.Value;
    public static JsonSchema World => WorldSchema.Value;

    /// <summary>The text of a built-in schema.</summary>
    public static string ReadText(string name)
    {
        using var stream = typeof(Schemas).Assembly.GetManifestResourceStream("schema/" + name)
            ?? throw new InvalidOperationException($"The schema {name} is not built into the tool.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>A string field's maxLength in a card, so the editor shows the same limits CI enforces.</summary>
    public static int CardFieldMaxLength(string field)
    {
        using var schema = JsonDocument.Parse(ReadText(SourceName));
        return schema.RootElement
            .GetProperty("$defs").GetProperty("card").GetProperty("properties")
            .GetProperty(field).GetProperty("maxLength").GetInt32();
    }

    /// <summary>Every schema error in <paramref name="instance"/>, at its JSON Pointer.</summary>
    public static List<Issue> Evaluate(JsonSchema schema, JsonElement instance)
    {
        var results = schema.Evaluate(instance, new EvaluationOptions { OutputFormat = OutputFormat.List });
        var issues = new List<Issue>();
        if (results.IsValid)
        {
            return issues;
        }
        foreach (var detail in results.Details ?? [])
        {
            foreach (var error in detail.Errors ?? new Dictionary<string, string>())
            {
                issues.Add(Issue.Error(detail.InstanceLocation.ToString(), error.Value));
            }
        }
        if (issues.Count == 0)
        {
            issues.Add(Issue.Error("", "The file does not match the schema."));
        }
        return issues;
    }

    private static JsonSchema Load(string name) => JsonSchema.FromText(ReadText(name));
}
