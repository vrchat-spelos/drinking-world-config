namespace DrinkingConfig.Tests;

public class SimilarCardsTests
{
    // Real cards, copied so that editing the deck never breaks these tests.
    private static readonly (string Title, string Content)[] Deck =
    [
        ("VBux?", "Drink if you've ever purchased VRChat Credits"),
        ("Cat owners drink", "Cat owners drink"),
        ("Only Whisper", "You must only whisper until your next turn"),
        ("Single people", "All single people must drink"),
        ("What are you looking at?", "Everyone looking into a mirror right now takes a shot"),
        ("Joke", "Tell a joke, if no one laughs then you must drink"),
        ("Bearded", "Bearded players drink"),
        ("Dance or Drink", "Dance or take a drink"),
        ("Hug", "Hug any player"),
        ("Homeboy", "Drink if you've never left your country"),
        ("Tea Time", "Go make yourself a cup of tea"),
        ("Furries", "Furries take two shots"),
    ];

    private static IReadOnlyList<SimilarCard> Find(string title, string content, int max = 6)
    {
        var cards = Deck.Append((title, content)).Select((card, i) => new Card(i, card.Item1, card.Item2, false)).ToList();
        return SimilarCards.Find(cards, cards.Count - 1, max);
    }

    [Theory]
    [InlineData("Big spender", "Take a shot if you bought VRChat credits", 0)]
    [InlineData("Feline", "Drink if you own a cat", 1)]
    [InlineData("Librarian", "Whisper for one round", 2)]
    [InlineData("Forever alone", "Everyone who is single takes a shot", 3)]
    [InlineData("Vain", "Anyone looking in the mirror drinks", 4)]
    [InlineData("Comedian", "Tell us a joke. If nobody laughs, take a sip", 5)]
    [InlineData("Move it", "Start dancing or take a shot", 7)]
    public void A_reworded_card_under_another_title_is_a_strong_match(string title, string content, int expected)
    {
        var best = Find(title, content)[0];
        Assert.Equal(expected, best.Card.Id);
        Assert.True(best.Score >= SimilarCards.StrongScore, $"Score {best.Score:F2}");
    }

    [Fact]
    public void Sharing_only_the_drinking_part_is_not_a_strong_match()
    {
        Assert.DoesNotContain(Find("Submarine", "Everyone who has been on a submarine drinks"), card => card.Score >= SimilarCards.StrongScore);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("The", "Everyone who is")]
    [InlineData("?!", "...")]
    public void A_draft_without_words_of_its_own_matches_nothing(string title, string content)
    {
        Assert.Empty(Find(title, content));
    }

    [Fact]
    public void The_card_itself_is_left_out_and_an_exact_copy_scores_one()
    {
        var found = Find("Hug", "Hug any player");
        Assert.Equal(8, Assert.Single(found).Card.Id);
        Assert.Equal(1, found[0].Score, 6);
    }

    [Fact]
    public void Matched_words_are_given_as_the_other_card_writes_them()
    {
        Assert.Equal(["Drink", "purchased", "VRChat", "Credits"], Find("", "Take a shot if you bought VRChat credits")[0].SharedWords);
    }

    [Fact]
    public void Retired_cards_are_found_too()
    {
        var found = SimilarCards.Find([new Card(0, "Hug", "Hug any player", true), new Card(1, "Cuddle", "Cuddle someone", false)], 1);
        Assert.True(Assert.Single(found).Card.Retired);
    }

    [Fact]
    public void Results_are_best_first_and_limited()
    {
        var found = Find("Drink", "Drink", max: 3);
        Assert.Equal(3, found.Count);
        Assert.Equal(found.OrderByDescending(card => card.Score), found);
    }
}
