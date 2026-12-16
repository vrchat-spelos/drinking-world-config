using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DrinkingConfig;

/// <summary>One card in the source file. Its ID is its position in the list.</summary>
public sealed record Card(int Id, string Title, string Content, bool Retired);

/// <summary>The source file, config/drinking-world.json, after it has passed the source schema.</summary>
public sealed record SourceConfig(string ConfigVersion, IReadOnlyList<string> InspectorUsernames, IReadOnlyList<Card> Cards)
{
    public const string SchemaReference = "../schema/source.schema.json";

    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        // A repeated key would otherwise keep its last value without a word.
        AllowDuplicateProperties = false,
    };

    // Apostrophes, quotes in text and non-ASCII stay readable instead of becoming \uXXXX.
    private static readonly JsonWriterOptions PrettyOptions = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonWriterOptions CompactOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Parses JSON, rejecting repeated keys. Throws <see cref="JsonException"/> on bad JSON.</summary>
    public static JsonDocument Parse(string json) => JsonDocument.Parse(json, ParseOptions);

    /// <summary>Reads a document that has passed the source schema.</summary>
    public static SourceConfig FromJson(JsonElement root)
    {
        string configVersion = root.GetProperty("ConfigVersion").GetString()!;
        var names = root.GetProperty("InspectorUsernames").EnumerateArray()
            .Select(name => name.GetString()!)
            .ToList();
        var cards = root.GetProperty("Cards").EnumerateArray()
            .Select(card => new Card(
                card.GetProperty("id").GetInt32(),
                card.GetProperty("title").GetString()!,
                card.GetProperty("content").GetString()!,
                card.TryGetProperty("retired", out var retired) && retired.ValueKind == JsonValueKind.True))
            .ToList();
        return new SourceConfig(configVersion, names, cards);
    }

    /// <summary>Reads the cards of a document that may break the schema, such as an older file or a draft.</summary>
    public static List<Card> ReadCardsLeniently(JsonElement root) =>
        root.GetProperty("Cards").EnumerateArray()
            .Select((card, i) => new Card(
                i,
                card.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "",
                card.TryGetProperty("content", out var content) ? content.GetString() ?? "" : "",
                card.TryGetProperty("retired", out var retired) && retired.ValueKind == JsonValueKind.True))
            .ToList();

    /// <summary>A copy whose ConfigVersion is the date of <paramref name="now"/>.</summary>
    public SourceConfig WithVersionFrom(DateTime now) =>
        this with { ConfigVersion = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };

    /// <summary>The source file's standard layout: what `format` and the editor write.</summary>
    public string ToSourceJson()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, PrettyOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", SchemaReference);
            writer.WriteString("ConfigVersion", ConfigVersion);
            WriteNames(writer);
            writer.WriteStartArray("Cards");
            foreach (var card in Cards)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", card.Id);
                WriteCardFields(writer, card);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    /// <summary>
    /// The file the world downloads: compact, with the published <paramref name="version"/>
    /// and without IDs, since a card's position is its ID.
    /// </summary>
    public string ToWorldJson(int version)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, CompactOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("Version", version);
            writer.WriteString("ConfigVersion", ConfigVersion);
            WriteNames(writer);
            writer.WriteStartArray("Cards");
            foreach (var card in Cards)
            {
                writer.WriteStartObject();
                WriteCardFields(writer, card);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private void WriteNames(Utf8JsonWriter writer)
    {
        writer.WriteStartArray("InspectorUsernames");
        foreach (var name in InspectorUsernames)
        {
            writer.WriteStringValue(name);
        }
        writer.WriteEndArray();
    }

    private static void WriteCardFields(Utf8JsonWriter writer, Card card)
    {
        writer.WriteString("title", card.Title);
        writer.WriteString("content", card.Content);
        if (card.Retired)
        {
            writer.WriteBoolean("retired", true);
        }
    }
}
