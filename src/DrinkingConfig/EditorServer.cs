using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace DrinkingConfig;

/// <summary>
/// The `edit` command: a page on 127.0.0.1 that edits the source file and checks it with
/// <see cref="Checker"/> as you type. It only saves the file; committing and pushing stay with you.
/// </summary>
public static class EditorServer
{
    // Every request that changes something must carry this header. A web page on another
    // site can't add it without a CORS preflight, which this server never answers.
    private const string RequestHeader = "X-Drinking-Config";

    public static int Run(string path, bool openBrowser)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"{path} does not exist.");
            return 1;
        }

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var editor = new Session(path);

        app.Use(async (context, next) =>
        {
            if (!IsLocalHost(context) || (!HttpMethods.IsGet(context.Request.Method) && !context.Request.Headers.ContainsKey(RequestHeader)))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next(context);
        });

        app.MapGet("/", () => Results.Content(ReadPage(), "text/html; charset=utf-8"));
        app.MapGet("/api/config", editor.Load);
        app.MapPost("/api/check", async (HttpRequest request) => editor.CheckDraft(await ReadBody(request)));
        app.MapPost("/api/similar", async (HttpRequest request) => FindSimilar(await ReadBody(request)));
        app.MapPut("/api/config", async (HttpRequest request) => editor.Save(await ReadBody(request)));

        app.Start();
        string address = app.Urls.First();
        Console.WriteLine($"Editing {path}");
        Console.WriteLine($"Open {address} in a browser. Press Ctrl+C to stop.");
        if (openBrowser)
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        app.WaitForShutdown();
        return 0;
    }

    // Refuses other host names, so a site that points its own name at 127.0.0.1 gets nothing.
    private static bool IsLocalHost(HttpContext context)
    {
        var host = context.Request.Host;
        return host.Host is "127.0.0.1" or "localhost" && host.Port == context.Connection.LocalPort;
    }

    private static async Task<string> ReadBody(HttpRequest request)
    {
        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private static string ReadPage()
    {
        using var stream = typeof(EditorServer).Assembly.GetManifestResourceStream("editor/index.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Body: {"cardId": the card to compare with the rest, "config": the edited config}.</summary>
    private static IResult FindSimilar(string body)
    {
        using var request = JsonDocument.Parse(body);
        var cards = SourceConfig.ReadCardsLeniently(request.RootElement.GetProperty("config"));
        int cardId = request.RootElement.GetProperty("cardId").GetInt32();
        if (cardId < 0 || cardId >= cards.Count)
        {
            return Results.BadRequest();
        }
        return Results.Json(new
        {
            similar = SimilarCards.Find(cards, cardId).Select(found => new
            {
                cardId = found.Card.Id,
                strong = found.Score >= SimilarCards.StrongScore,
                sharedWords = found.SharedWords,
            }),
        });
    }

    private static object ToJson(IEnumerable<Issue> issues) => issues.Select(issue => new
    {
        severity = issue.Severity.ToString().ToLowerInvariant(),
        location = issue.Location,
        message = issue.Message,
        cardId = issue.CardId,
    });

    /// <summary>The file being edited, and the committed copy that edits are compared with.</summary>
    private sealed class Session(string path)
    {
        private readonly Lock _fileLock = new();
        private string? _baseJson;

        public IResult Load()
        {
            lock (_fileLock)
            {
                string text = File.ReadAllText(path);
                _baseJson = ReadCommittedCopy();
                var result = Checker.Check(text, _baseJson);
                return Results.Json(new
                {
                    path,
                    text,
                    hash = Hash(text),
                    comparedWith = _baseJson == null ? null : "the last commit",
                    limits = new
                    {
                        title = Schemas.CardFieldMaxLength("title"),
                        content = Schemas.CardFieldMaxLength("content"),
                    },
                    issues = ToJson(result.Issues),
                });
            }
        }

        public IResult CheckDraft(string draftJson)
        {
            var result = Checker.Check(draftJson, _baseJson);
            return Results.Json(new { issues = ToJson(result.Issues) });
        }

        /// <summary>Body: {"hash": the file's hash when loaded, "config": the edited config}.</summary>
        public IResult Save(string body)
        {
            string expectedHash;
            string draftJson;
            using (var request = JsonDocument.Parse(body))
            {
                expectedHash = request.RootElement.GetProperty("hash").GetString() ?? "";
                draftJson = request.RootElement.GetProperty("config").GetRawText();
            }

            var result = Checker.Check(draftJson, _baseJson);
            if (result.Config == null)
            {
                // Only a config that matches the schema can be written in the standard layout.
                return Results.Json(new { saved = false, reason = "Fix the errors first.", issues = ToJson(result.Issues) },
                    statusCode: StatusCodes.Status422UnprocessableEntity);
            }

            lock (_fileLock)
            {
                if (Hash(File.ReadAllText(path)) != expectedHash)
                {
                    return Results.Json(new { saved = false, reason = "The file changed on disk since it was loaded. Reload to see the change; your edits here would be lost." },
                        statusCode: StatusCodes.Status409Conflict);
                }
                var config = result.Config.WithVersionFrom(DateTime.Now);
                string text = config.ToSourceJson();
                File.WriteAllText(path, text);
                return Results.Json(new { saved = true, hash = Hash(text), configVersion = config.ConfigVersion, issues = ToJson(result.Issues) });
            }
        }

        /// <summary>The file as of the last commit, or null outside git or for a new file.</summary>
        private string? ReadCommittedCopy()
        {
            var start = new ProcessStartInfo("git")
            {
                WorkingDirectory = Path.GetDirectoryName(path)!,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            foreach (string arg in new[] { "show", "HEAD:./" + Path.GetFileName(path) })
            {
                start.ArgumentList.Add(arg);
            }
            try
            {
                using var git = Process.Start(start)!;
                string output = git.StandardOutput.ReadToEnd();
                git.WaitForExit();
                return git.ExitCode == 0 ? output : null;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }

        private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
