using DrinkingConfig;

const string DefaultPath = "config/drinking-world.json";
const string Usage = """
    Usage: DrinkingConfig <command> [options]

      check  [file] [--base <file>]               Check the source file. --base compares with the
                                                  published source: cards may never be removed.
      format [file]                               Rewrite the source file in the standard layout.
      build  [file] --version <n> --out <file>    Check, then write the file the world downloads.
      edit   [file] [--no-browser]                Open the local editor in the browser.

    [file] defaults to config/drinking-world.json, so run it from the repository root.
    """;

try
{
    return Run(args);
}
catch (UsageException exception)
{
    Console.Error.WriteLine(exception.Message);
    Console.Error.WriteLine();
    Console.Error.WriteLine(Usage);
    return 2;
}
catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

static int Run(string[] args)
{
    if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
    {
        Console.WriteLine(Usage);
        return args.Length == 0 ? 2 : 0;
    }

    var options = Options.Parse(args.Skip(1).ToArray());
    string path = options.Positional ?? DefaultPath;
    return args[0] switch
    {
        "check" => Check(path, options.Value("--base")),
        "format" => Format(path),
        "build" => Build(path, options.RequiredInt("--version"), options.Required("--out")),
        "edit" => EditorServer.Run(Path.GetFullPath(path), openBrowser: !options.Flag("--no-browser")),
        _ => throw new UsageException($"Unknown command \"{args[0]}\"."),
    };
}

static int Check(string path, string? basePath)
{
    string? baseJson = basePath == null ? null : File.ReadAllText(basePath);
    var result = Checker.Check(File.ReadAllText(path), baseJson, requireStandardLayout: true);
    Report(path, result.Issues);
    if (result.HasErrors)
    {
        return 1;
    }
    Console.WriteLine($"{path}: OK, {result.Config!.Cards.Count} cards"
        + (basePath == null ? " (not compared with a published version)" : ""));
    return 0;
}

static int Format(string path)
{
    var result = Checker.Check(File.ReadAllText(path));
    if (result.Config == null)
    {
        Report(path, result.Issues);
        Console.Error.WriteLine("Fix the errors above first: only a file that matches the schema can be formatted.");
        return 1;
    }
    File.WriteAllText(path, result.Config.ToSourceJson());
    Console.WriteLine($"{path}: formatted");
    return 0;
}

static int Build(string path, int version, string outPath)
{
    var result = Checker.Check(File.ReadAllText(path), requireStandardLayout: true);
    Report(path, result.Issues.Where(issue => issue.Severity != Severity.Info));
    if (result.HasErrors)
    {
        return 1;
    }

    string json = result.Config!.ToWorldJson(version);
    using (var document = SourceConfig.Parse(json))
    {
        // The world's contract: if this fails, the build itself is wrong, not the source.
        var problems = Schemas.Evaluate(Schemas.World, document.RootElement);
        if (problems.Count > 0)
        {
            Report(outPath, problems);
            return 1;
        }
    }

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
    File.WriteAllText(outPath, json);
    Console.WriteLine($"{outPath}: version {version}, {result.Config.Cards.Count} cards, {json.Length / 1024} KB");
    return 0;
}

static void Report(string path, IEnumerable<Issue> issues)
{
    bool inActions = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
    foreach (var issue in issues)
    {
        if (inActions && issue.Severity != Severity.Info)
        {
            string level = issue.Severity == Severity.Error ? "error" : "warning";
            string title = issue.Location.Length == 0 ? "file" : issue.Location;
            Console.WriteLine($"::{level} file={EscapeProperty(path)},title={EscapeProperty(title)}::{EscapeData(issue.Message)}");
        }
        else
        {
            var writer = issue.Severity == Severity.Info ? Console.Out : Console.Error;
            writer.WriteLine($"{path}: {issue}");
        }
    }
}

// GitHub Actions workflow-command escaping.
static string EscapeData(string value) => value.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");

static string EscapeProperty(string value) => EscapeData(value).Replace(":", "%3A").Replace(",", "%2C");

/// <summary>A bad command line: print the usage and exit with 2.</summary>
sealed class UsageException(string message) : Exception(message);

/// <summary>One optional positional argument and --name value or --flag options.</summary>
sealed class Options
{
    private readonly Dictionary<string, string?> _named = [];

    public string? Positional { get; private set; }

    public static Options Parse(string[] args)
    {
        var options = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg is "--no-browser")
            {
                options._named[arg] = null;
            }
            else if (arg.StartsWith("--"))
            {
                if (i + 1 >= args.Length)
                {
                    throw new UsageException($"{arg} needs a value.");
                }
                options._named[arg] = args[++i];
            }
            else if (options.Positional == null)
            {
                options.Positional = arg;
            }
            else
            {
                throw new UsageException($"Unexpected argument \"{arg}\".");
            }
        }
        return options;
    }

    public bool Flag(string name) => _named.ContainsKey(name);

    public string? Value(string name) => _named.GetValueOrDefault(name);

    public string Required(string name) => Value(name) ?? throw new UsageException($"{name} is required.");

    public int RequiredInt(string name) =>
        int.TryParse(Required(name), out int value) && value > 0
            ? value
            : throw new UsageException($"{name} must be a whole number above 0.");
}
