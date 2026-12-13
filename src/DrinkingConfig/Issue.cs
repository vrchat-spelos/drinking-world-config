using System.Text.RegularExpressions;

namespace DrinkingConfig;

public enum Severity
{
    /// <summary>Blocks the build and publishing.</summary>
    Error,
    /// <summary>Probably a mistake, but allowed.</summary>
    Warning,
    /// <summary>A note about what changed, such as a card added or edited.</summary>
    Info,
}

/// <summary>
/// One finding. <see cref="Location"/> is a JSON Pointer into the source file, such as
/// "/Cards/12/title", or "" for the whole file.
/// </summary>
public sealed partial record Issue(Severity Severity, string Location, string Message)
{
    public static Issue Error(string location, string message) => new(Severity.Error, location, message);
    public static Issue Warning(string location, string message) => new(Severity.Warning, location, message);
    public static Issue Info(string location, string message) => new(Severity.Info, location, message);

    /// <summary>The card the issue is about, or null.</summary>
    public int? CardId
    {
        get
        {
            var match = CardPointer().Match(Location);
            return match.Success ? int.Parse(match.Groups[1].Value) : null;
        }
    }

    public override string ToString()
    {
        var where = Location.Length == 0 ? "file" : Location;
        return $"{Severity.ToString().ToLowerInvariant()}: {where}: {Message}";
    }

    [GeneratedRegex(@"^/Cards/(\d+)(/|$)")]
    private static partial Regex CardPointer();
}
