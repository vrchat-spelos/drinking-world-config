using System.Text.Json;

namespace DrinkingConfig;

/// <summary>What <see cref="Checker.Check"/> found, and the config when it could be read.</summary>
public sealed record CheckResult(IReadOnlyList<Issue> Issues, SourceConfig? Config)
{
    public bool HasErrors => Issues.Any(issue => issue.Severity == Severity.Error);
}

/// <summary>
/// Every rule for the source file, shared by `check`, `build` and the editor so they never disagree:
/// the source schema first, then the rules a schema can't express.
/// </summary>
public static class Checker
{
    /// <param name="json">The source file's text.</param>
    /// <param name="baseJson">
    /// The last published source, to compare against: cards may be added, edited or retired,
    /// never removed. Null when there is nothing to compare with.
    /// </param>
    /// <param name="requireStandardLayout">Fail unless the text is exactly what `format` writes.</param>
    public static CheckResult Check(string json, string? baseJson = null, bool requireStandardLayout = false)
    {
        var issues = new List<Issue>();
        JsonDocument document;
        try
        {
            document = SourceConfig.Parse(json);
        }
        catch (JsonException exception)
        {
            issues.Add(Issue.Error("", "Not valid JSON: " + exception.Message));
            return new CheckResult(issues, null);
        }

        SourceConfig config;
        using (document)
        {
            issues.AddRange(Schemas.Evaluate(Schemas.Source, document.RootElement));
            if (issues.Count > 0)
            {
                return new CheckResult(issues, null);
            }
            config = SourceConfig.FromJson(document.RootElement);
        }

        CheckNames(config, issues);
        CheckCards(config, issues);
        if (requireStandardLayout && json != config.ToSourceJson())
        {
            issues.Add(Issue.Error("", "The file is not in the standard layout. Run `format` to fix it."));
        }
        if (baseJson != null)
        {
            CompareWithBase(config, baseJson, issues);
        }
        return new CheckResult(issues, config);
    }

    // House style: no full stop at the end. An ellipsis ("Back in my day...") is fine.
    private static void CheckEnding(string text, string at, List<Issue> issues)
    {
        if (text.EndsWith('.') && !text.EndsWith(".."))
        {
            issues.Add(Issue.Warning(at, "Ends with a full stop. Cards leave it out; an ellipsis (...) is fine."));
        }
    }

    private static void CheckNames(SourceConfig config, List<Issue> issues)
    {
        for (int i = 0; i < config.InspectorUsernames.Count; i++)
        {
            string name = config.InspectorUsernames[i];
            if (name != name.Trim())
            {
                issues.Add(Issue.Error($"/InspectorUsernames/{i}", "Starts or ends with a space, so it never matches a display name."));
            }
        }
    }

    private static void CheckCards(SourceConfig config, List<Issue> issues)
    {
        var firstWithText = new Dictionary<string, int>();
        for (int i = 0; i < config.Cards.Count; i++)
        {
            var card = config.Cards[i];
            string at = $"/Cards/{i}";
            if (card.Id != i)
            {
                issues.Add(Issue.Error(at + "/id", $"The ID is {card.Id}, but this is card number {i} in the list. "
                    + "A card's ID is its position, so IDs must count up from 0: never move or delete a card."));
            }

            CheckText(card.Title, at + "/title", allowNewLines: false, issues);
            CheckText(card.Content, at + "/content", allowNewLines: true, issues);
            CheckEnding(card.Title, at + "/title", issues);
            CheckEnding(card.Content, at + "/content", issues);

            string key = card.Content.Trim().ToLowerInvariant();
            if (firstWithText.TryGetValue(key, out int first))
            {
                issues.Add(Issue.Warning(at + "/content", $"Same text as card {first}."));
            }
            else
            {
                firstWithText[key] = i;
            }
        }
    }

    private static void CheckText(string text, string at, bool allowNewLines, List<Issue> issues)
    {
        if (text != text.Trim())
        {
            issues.Add(Issue.Error(at, "Starts or ends with a space or a line break."));
        }
        foreach (char c in text)
        {
            if (c == '\n' && allowNewLines)
            {
                continue;
            }
            if (char.IsControl(c))
            {
                string what = c == '\n' ? "a line break, which a title can't have" : $"the control character U+{(int)c:X4}";
                issues.Add(Issue.Error(at, $"Contains {what}."));
                return;
            }
        }
    }

    private static void CompareWithBase(SourceConfig config, string baseJson, List<Issue> issues)
    {
        List<Card> before;
        try
        {
            before = ReadBaseCards(baseJson);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            issues.Add(Issue.Warning("", "Could not read the published version to compare with: " + exception.Message));
            return;
        }

        var after = config.Cards;
        if (after.Count < before.Count)
        {
            int removed = before.Count - after.Count;
            issues.Add(Issue.Error("/Cards", $"{removed} card(s) fewer than the published version, which has {before.Count}. "
                + "Cards are never deleted, because every later card would get a new ID: retire it with \"retired\": true."));
        }

        int shared = Math.Min(before.Count, after.Count);
        for (int i = 0; i < shared; i++)
        {
            string at = $"/Cards/{i}";
            if (before[i].Title != after[i].Title || before[i].Content != after[i].Content)
            {
                issues.Add(Issue.Info(at, $"Edited card {i}."));
            }
            if (before[i].Retired != after[i].Retired)
            {
                issues.Add(Issue.Info(at, after[i].Retired ? $"Retired card {i}." : $"Brought card {i} back into play."));
            }
        }
        if (after.Count > before.Count)
        {
            string range = after.Count - before.Count == 1 ? $"ID {before.Count}" : $"IDs {before.Count}-{after.Count - 1}";
            issues.Add(Issue.Info("/Cards", $"Added {after.Count - before.Count} card(s), {range}."));
        }
    }

    /// <summary>The published cards, read leniently: an older file may break rules added since.</summary>
    private static List<Card> ReadBaseCards(string baseJson)
    {
        using var document = JsonDocument.Parse(baseJson);
        return document.RootElement.GetProperty("Cards").EnumerateArray()
            .Select((card, i) => new Card(
                i,
                card.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "",
                card.TryGetProperty("content", out var content) ? content.GetString() ?? "" : "",
                card.TryGetProperty("retired", out var retired) && retired.ValueKind == JsonValueKind.True))
            .ToList();
    }
}
