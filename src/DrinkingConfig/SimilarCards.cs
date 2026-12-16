using System.Text.RegularExpressions;

namespace DrinkingConfig;

/// <summary>A card that resembles another one.</summary>
/// <param name="Score">0 to 1, where 1 means the same words.</param>
/// <param name="SharedWords">The words of this card that matched, as written in it.</param>
public sealed record SimilarCard(Card Card, double Score, IReadOnlyList<string> SharedWords);

/// <summary>
/// Finds cards that may already say what a new card says, so the editor can show them while you type.
/// It compares words, not meaning: filler words are ignored, word endings and <see cref="Synonyms"/> are
/// evened out, and a word counts for more the fewer cards use it (TF-IDF with cosine similarity).
/// This is only a hint, never an issue: many cards resemble each other on purpose.
/// </summary>
public static partial class SimilarCards
{
    /// <summary>At this score or above, two cards are probably the same idea.</summary>
    public const double StrongScore = 0.6;

    private const double MinScore = 0.27;

    // Titles are often a joke about the card rather than what it says.
    private const double TitleWeight = 0.4;

    // A draft is compared while it is still short, so part of the score is how much of it the other card covers.
    private const double CoverageShare = 0.3;

    // Words on nearly every card, or that carry no idea of their own.
    private static readonly HashSet<string> FillerWords = Words("""
        a about after again all also an and another any anybody anyone are as at away be because been before being both but by
        can cannot cant choose could did didnt do does doesnt doing dont down each either else every ever everybody everyone everything
        for from get gets give go goes going got group had has have havent having he her hers him his how i id if ill im in
        into is isnt it its ive just least let lets like make makes making many may me more most must my next no nobody not now of
        off on one ones or other others our out over person people pick picks play player players playing put round rounds
        shall she should so some somebody someone something take takes taken taking than that thats the their theirs them
        then there these they theyre theyve this those to too turn turns until up us very was wasnt way we were what
        whatever when where which while who whoever whom whos whose why will with without wont would wouldnt you youd youll
        your youre yours yourself youve
        """);

    // Words that mean the same on a card. One group per line; add to it when a duplicate slips through.
    private static readonly Dictionary<string, string> Synonyms = SynonymGroups("""
        drink drank shot sip beverage booze
        buy bought purchase
        speak spoke spoken talk
        say said
        tell told
        quiet silent silence mute
        still motionless freeze frozen
        clothes clothing
        job work employed
        kid child children childhood
        girl female woman women lady
        boy male man men guy gentleman gentlemen
        pc desktop
        phone mobile smartphone
        picture photo selfie
        movie film
        favorite favourite
        color colour
        country nation
        mum mom mother momma
        dad father daddy
        bathroom toilet
        sick vomit puke
        kinky kink fetish
        relationship dating married couple
        fbt fullbody
        hug cuddle
        big large
        sing sang song
        wear wore worn
        master host
        visit travel
        sit sat seat
        stand stood
        friend buddy
        ai chatbot chatgpt claude gemini
        car drive drove
        eat ate eaten food snack
        sleep slept asleep
        gay homosexual
        penis dick cock
        butt bum ass
        smoke smoker cigarette
        """);

    /// <summary>The cards most like card <paramref name="index"/>, best first. Retired cards count too.</summary>
    public static IReadOnlyList<SimilarCard> Find(IReadOnlyList<Card> cards, int index, int max = 6)
    {
        var terms = cards.Select(TermsOf).ToList();
        var cardsWithTerm = terms.SelectMany(card => card.Keys).CountBy(term => term).ToDictionary();

        // A term only the draft uses can't match anything, so it must not weigh more than a rare one that can.
        double Rarity(string term) => Math.Log(1 + cards.Count / (double)Math.Max(cardsWithTerm[term], 3));
        double Squared(Dictionary<string, double> card) => card.Sum(term => Math.Pow(term.Value * Rarity(term.Key), 2));

        var draft = terms[index];
        double draftSquared = Squared(draft);
        if (draftSquared == 0)
        {
            return [];
        }

        var found = new List<SimilarCard>();
        for (int i = 0; i < cards.Count; i++)
        {
            var other = terms[i];
            var shared = draft.Keys.Where(other.ContainsKey).ToHashSet();
            if (i == index || shared.Count == 0)
            {
                continue;
            }
            double product = shared.Sum(term => draft[term] * other[term] * Math.Pow(Rarity(term), 2));
            double cosine = product / Math.Sqrt(draftSquared * Squared(other));
            double coverage = Math.Min(1, product / draftSquared);
            double score = (1 - CoverageShare) * cosine + CoverageShare * coverage;
            if (score >= MinScore)
            {
                found.Add(new SimilarCard(cards[i], Math.Min(1, score), WordsFor(cards[i], shared)));
            }
        }
        return found.OrderByDescending(card => card.Score).ThenBy(card => card.Card.Id).Take(max).ToList();
    }

    /// <summary>The card's terms and how much each counts before rarity.</summary>
    private static Dictionary<string, double> TermsOf(Card card)
    {
        var terms = new Dictionary<string, double>();
        foreach (string word in Split(card.Title))
        {
            terms[ToTerm(word)] = TitleWeight;
        }
        foreach (string word in Split(card.Content))
        {
            terms[ToTerm(word)] = 1;
        }
        return terms;
    }

    private static List<string> WordsFor(Card card, HashSet<string> terms) =>
        Split(card.Title + "\n" + card.Content)
            .Where(word => terms.Contains(ToTerm(word)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static IEnumerable<string> Split(string text) =>
        Word().Matches(text).Select(match => match.Value).Where(word => !FillerWords.Contains(Normalize(word)));

    private static string ToTerm(string word)
    {
        string stem = Stem(Normalize(word));
        return Synonyms.GetValueOrDefault(stem, stem);
    }

    // "You've" and "you’ve" become "youve", and "player's" becomes "players".
    private static string Normalize(string word) => word.ToLowerInvariant().Replace("'", "").Replace("’", "");

    /// <summary>
    /// Cuts common English endings, so "dance", "dances" and "dancing" match. The result need not be
    /// a word; it only has to be the same for forms of one word.
    /// </summary>
    private static string Stem(string word)
    {
        if (word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss") && !word.EndsWith("us"))
        {
            word = word.EndsWith("ies") ? word[..^3] + "y" : word[..^1];
        }
        foreach (string ending in new[] { "ing", "est", "ed", "er" })
        {
            if (word.Length >= ending.Length + 3 && word.EndsWith(ending))
            {
                word = word[..^ending.Length];
                if (word[^1] == word[^2] && word[^1] is not ('l' or 's'))
                {
                    word = word[..^1];
                }
                break;
            }
        }
        if (word.Length > 3 && word.EndsWith('e'))
        {
            word = word[..^1];
        }
        return word.Length > 2 && word.EndsWith('y') ? word[..^1] + "i" : word;
    }

    private static HashSet<string> Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet();

    private static Dictionary<string, string> SynonymGroups(string lines)
    {
        var groups = new Dictionary<string, string>();
        foreach (string line in lines.Split('\n'))
        {
            var stems = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Stem).ToList();
            foreach (string stem in stems)
            {
                groups[stem] = stems[0];
            }
        }
        return groups;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’][\p{L}]+)*")]
    private static partial Regex Word();
}
