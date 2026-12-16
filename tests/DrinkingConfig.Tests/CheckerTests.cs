using System.Text.Json;
using System.Text.Json.Nodes;

namespace DrinkingConfig.Tests;

public class CheckerTests
{
    private static string Source(params (string Title, string Content)[] cards)
    {
        var config = new SourceConfig("2026-12-16", ["Spelos"], cards.Select((card, i) => new Card(i, card.Title, card.Content, false)).ToList());
        return config.ToSourceJson();
    }

    private static string Edit(string json, Action<JsonObject> change)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    private static Issue SingleError(CheckResult result) =>
        Assert.Single(result.Issues, issue => issue.Severity == Severity.Error);

    [Fact]
    public void The_repository_config_passes()
    {
        string path = Path.Combine(RepositoryRoot(), "config", "drinking-world.json");
        var result = Checker.Check(File.ReadAllText(path), requireStandardLayout: true);
        Assert.False(result.HasErrors, string.Join("\n", result.Issues));
    }

    [Fact]
    public void A_valid_config_has_no_issues()
    {
        var result = Checker.Check(Source(("Toast", "Everyone drinks"), ("Rhyme", "Say a rhyme or drink")), requireStandardLayout: true);
        Assert.Empty(result.Issues);
        Assert.Equal(2, result.Config!.Cards.Count);
    }

    [Fact]
    public void Broken_json_is_an_error()
    {
        var result = Checker.Check("{\"Cards\": [");
        Assert.StartsWith("Not valid JSON", SingleError(result).Message);
        Assert.Null(result.Config);
    }

    [Fact]
    public void A_repeated_key_is_an_error()
    {
        string json = """{"InspectorUsernames": [], "Cards": [{"id": 0, "title": "A", "title": "B", "content": "C"}]}""";
        Assert.StartsWith("Not valid JSON", SingleError(Checker.Check(json)).Message);
    }

    [Fact]
    public void A_misspelled_field_fails_the_schema()
    {
        string json = Edit(Source(("Toast", "Everyone drinks")), root => root["Cards"]![0]!["contnet"] = "typo");
        var result = Checker.Check(json);
        Assert.True(result.HasErrors);
        Assert.Null(result.Config);
    }

    [Fact]
    public void Retired_false_fails_the_schema_so_the_flag_is_either_true_or_absent()
    {
        string json = Edit(Source(("Toast", "Everyone drinks")), root => root["Cards"]![0]!["retired"] = false);
        Assert.True(Checker.Check(json).HasErrors);
    }

    [Fact]
    public void A_title_over_the_limit_fails_the_schema()
    {
        int max = Schemas.CardFieldMaxLength("title");
        Assert.True(Checker.Check(Source((new string('x', max + 1), "Drink"))).HasErrors);
        Assert.False(Checker.Check(Source((new string('x', max), "Drink"))).HasErrors);
    }

    [Fact]
    public void An_id_that_is_not_the_cards_position_is_an_error()
    {
        string json = Edit(Source(("A", "a"), ("B", "b")), root => root["Cards"]![1]!["id"] = 5);
        var error = SingleError(Checker.Check(json));
        Assert.Equal("/Cards/1/id", error.Location);
        Assert.Equal(1, error.CardId);
    }

    [Theory]
    [InlineData(" Toast", "Drink", "/Cards/0/title")]
    [InlineData("Toast", "Drink ", "/Cards/0/content")]
    [InlineData("Two\nlines", "Drink", "/Cards/0/title")]
    [InlineData("Toast", "Tab\there", "/Cards/0/content")]
    public void Stray_whitespace_and_control_characters_are_errors(string title, string content, string location)
    {
        Assert.Equal(location, SingleError(Checker.Check(Source((title, content)))).Location);
    }

    [Fact]
    public void Content_may_have_line_breaks()
    {
        Assert.False(Checker.Check(Source(("Toast", "First\nSecond"))).HasErrors);
    }

    [Fact]
    public void Repeated_text_is_a_warning_on_the_later_card()
    {
        var issue = Assert.Single(Checker.Check(Source(("A", "Drink"), ("B", "drink "))).Issues,
            issue => issue.Severity == Severity.Warning);
        Assert.Equal(1, issue.CardId);
    }

    [Fact]
    public void A_full_stop_at_the_end_is_a_warning_but_an_ellipsis_is_not()
    {
        var issues = Checker.Check(Source(("Title.", "Drink."), ("Back in my day...", "We all drink..."))).Issues;
        Assert.Equal(["/Cards/0/title", "/Cards/0/content"],
            issues.Where(issue => issue.Severity == Severity.Warning).Select(issue => issue.Location));
    }

    [Fact]
    public void Removing_a_published_card_is_an_error()
    {
        string published = Source(("A", "a"), ("B", "b"));
        var error = SingleError(Checker.Check(Source(("A", "a")), published));
        Assert.Equal("/Cards", error.Location);
    }

    [Fact]
    public void Adding_editing_and_retiring_against_the_published_version_are_notes()
    {
        string published = Source(("A", "a"), ("B", "b"));
        string edited = Edit(Source(("A", "changed"), ("B", "b"), ("C", "c")), root => root["Cards"]![1]!["retired"] = true);
        var result = Checker.Check(edited, published);
        Assert.False(result.HasErrors);
        Assert.Equal(
            ["Edited card 0.", "Retired card 1.", "Added 1 card(s), ID 2."],
            result.Issues.Select(issue => issue.Message));
    }

    [Fact]
    public void An_unreadable_published_version_is_a_warning_not_an_error()
    {
        var result = Checker.Check(Source(("A", "a")), "not json");
        Assert.False(result.HasErrors);
        Assert.Contains(result.Issues, issue => issue.Severity == Severity.Warning);
    }

    [Fact]
    public void Another_layout_is_an_error_only_when_the_standard_layout_is_required()
    {
        string compact = JsonNode.Parse(Source(("A", "a")))!.ToJsonString();
        Assert.False(Checker.Check(compact).HasErrors);
        Assert.Contains("format", SingleError(Checker.Check(compact, requireStandardLayout: true)).Message);
    }

    [Fact]
    public void The_standard_layout_keeps_apostrophes_and_non_ascii_readable()
    {
        string json = Source(("Jack's", "Drink a café au lait \"now\""));
        Assert.Contains("Jack's", json);
        Assert.Contains("café", json);
        Assert.Contains("\\\"now\\\"", json);
        Assert.EndsWith("}\n", json);
        Assert.DoesNotContain("\r", json);
    }

    [Fact]
    public void The_world_file_has_both_versions_no_ids_and_retired_only_when_true()
    {
        var config = new SourceConfig("2026-12-16", ["Spelos"], [new Card(0, "A", "a", false), new Card(1, "B", "b", true)]);
        string json = config.ToWorldJson(7);
        Assert.Equal("""{"Version":7,"ConfigVersion":"2026-12-16","InspectorUsernames":["Spelos"],"Cards":[{"title":"A","content":"a"},{"title":"B","content":"b","retired":true}]}""", json);
        using var document = JsonDocument.Parse(json);
        Assert.Empty(Schemas.Evaluate(Schemas.World, document.RootElement));
    }

    [Theory]
    [InlineData("")]
    [InlineData("16.12.2026")]
    [InlineData("v2026-12-16")]
    public void A_config_version_that_is_not_a_date_is_an_error(string configVersion)
    {
        string json = Edit(Source(("A", "a")), root => root["ConfigVersion"] = configVersion);
        Assert.Contains(Checker.Check(json).Issues, issue => issue.Severity == Severity.Error && issue.Location == "/ConfigVersion");
    }

    [Fact]
    public void Saving_sets_the_config_version_to_the_date_and_keeps_the_rest()
    {
        var before = Checker.Check(Source(("A", "a"))).Config!;
        var after = before.WithVersionFrom(new DateTime(2027, 1, 5, 23, 59, 0));
        Assert.Equal("2027-01-05", after.ConfigVersion);
        Assert.Equal(before.ToSourceJson().Replace("2026-12-16", "2027-01-05"), after.ToSourceJson());
    }

    [Fact]
    public void The_card_limits_are_read_from_the_schema()
    {
        Assert.Equal(60, Schemas.CardFieldMaxLength("title"));
        Assert.Equal(400, Schemas.CardFieldMaxLength("content"));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("No global.json above the test output.");
    }
}
