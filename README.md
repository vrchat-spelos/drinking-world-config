# Drinking World config

The cards and settings of the VRChat world **Drinking World**. Every player downloads them when they join, so they change without a world upload.

- **Edit:** [`config/drinking-world.json`](config/drinking-world.json), the source.
- **Published:** `https://vrchat-spelos.github.io/drinking-world-config/drinking-world.json`, built from the source by CI on every push to `main`. Never edit it by hand.
- **Format:** [`schema/source.schema.json`](schema/source.schema.json) for the source, and [`schema/drinking-world.schema.json`](schema/drinking-world.schema.json) for the file the world reads.

## Editing

```sh
dotnet run --project src/DrinkingConfig -- edit
```

This opens a local editor in your browser. With it you can:

- search the cards
- edit, add or retire a card
- preview a card roughly as it looks in the world
- see **similar cards** beside the one you're editing, so you notice when an idea is already in the deck under another title or wording

Similar cards are a hint only: they never show up as a problem or fail CI. The comparison runs locally and looks at words, not meaning. If it misses a duplicate because the two cards use different words for the same thing, add those words to the synonym list in [`SimilarCards.cs`](src/DrinkingConfig/SimilarCards.cs).

It checks your changes as you type, with the same rules CI uses. It only saves the file: review the diff, commit and push yourself. You need the .NET 10 SDK. Run every command from the repository root.

You can also edit the JSON by hand, in any editor. Run `format` afterwards so the layout matches, and set `ConfigVersion` to today's date yourself.

### Rules

A card's **ID is its position** in the list, and the world syncs only the ID between players. Players who joined before and after a change hold different copies of the list, so a card must never move.

- **Add** cards at the end only, with the next `id`.
- **Never delete or reorder** a card. To take one out of play, add `"retired": true`. To fix one urgently, replace its text.
- `id` must equal the card's position, counting from 0. CI checks this, so a moved card fails instead of silently shifting every card after it.
- A title is one line, up to 60 characters. Text is up to 400 characters and may have line breaks. Neither may start or end with a space.
  - Leave out the full stop at the end; an ellipsis (`...`) is fine. This is a warning, not an error.
  - In the world, both texts shrink to fit their box, so long text gets small rather than cut off.
  - The limits are a margin over the longest current card: 40 and 247 characters.
- `InspectorUsernames` lists the VRChat display names that see the in-world debug panel.
- `ConfigVersion` is the date the config last changed, such as `2026-12-16`. The world shows it to players. The editor sets it to today, in your local time, on every save.
- Don't set `Version`: CI sets it when publishing. It tells two changes on the same day apart.

## Commands

```sh
dotnet run --project src/DrinkingConfig -- check [file] [--base <file>]
dotnet run --project src/DrinkingConfig -- format [file]
dotnet run --project src/DrinkingConfig -- build [file] --version <n> --out <file>
dotnet run --project src/DrinkingConfig -- edit [file] [--no-browser]
dotnet test
```

`check` exits with 1 on any error. `--base` compares with an older copy and fails if cards were removed. Warnings, such as two cards with the same text, never fail.

## Publishing

The [`config`](.github/workflows/config.yml) workflow runs on every PR and every push.

1. **Check.** It runs the tests, then `check` against the published config: the PR's target branch, or `main` before the push.
2. **Publish.** This step runs on `main` only. It builds `drinking-world.json` and deploys it to GitHub Pages with the workflow's own token, so there is no secret to manage.
   - **Version.** The published `Version` is 2 plus the number of commits on `main` that changed the config, so it only ever grows.
   - **Older runs.** A run that waited behind a newer push does not publish.
   - **When players see it.** Players who join get the new file within about 10 minutes, the Pages cache time. Players already in an instance keep the copy they loaded.

**Rolling back.** Revert the commit and push. The revert publishes as a new, higher version. If the bad change added cards, retire them instead of deleting them.

The world also ships a built-in copy of this file. It uses that copy when the download fails, so update the copy before each world upload: in Unity, use **Drinking World → Update built-in config**.

## Setup

Done once:

- **GitHub Pages.** Under *Settings → Pages*, set *Source* to **GitHub Actions**.
- **Branch ruleset (optional).** Block force pushes to `main`. Version numbers are counted from its history.

## Licenses

The tool uses [JsonSchema.Net](https://github.com/gregsdennis/json-everything). Its code is MIT-licensed. Its NuGet packages come with an [Open Source Maintenance Fee agreement](https://www.nuget.org/packages/JsonSchema.Net/9.7.2/License), which exempts anyone with an annual gross revenue under US$10,000.
