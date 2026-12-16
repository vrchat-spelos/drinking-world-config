# Agent guide

This public repository holds the Drinking World config, its schemas, the `DrinkingConfig` .NET tool, and the CI that publishes the config to GitHub Pages. The world's Unity project lives elsewhere and is private. [README.md](README.md) explains the rules for cards and how publishing works; read it first.

- **What players get.** Everything pushed to `main` reaches players: CI publishes on every push.
  - Commit or push only when the owner asks.
  - Never commit anything private: no credentials, tokens, or personal details beyond the public display names in `InspectorUsernames`.
- **Card order.** Never reorder, delete or renumber cards in `config/drinking-world.json`. A card's ID is its position, and players in one instance can hold different versions of the list. Retire a card with `"retired": true` instead.
- **One set of rules.** The rules live in `src/DrinkingConfig/Checker.cs` and the two schemas under `schema/`. `check`, `build` and the editor all use them.
  - When you change a rule, keep the schema, the checker and the README in step.
  - Add a test in `tests/DrinkingConfig.Tests`.
- **What the world reads.** `schema/drinking-world.schema.json` describes the file the world parses, in `RemoteConfig.cs` and `CardDeck.cs` of the Unity project.
  - Adding an optional key is safe, because older world builds ignore keys they don't know.
  - Renaming or removing a key, or changing a type, needs a world upload first.
- **Before finishing.**
  - Run `dotnet test`.
  - Run `dotnet run --project src/DrinkingConfig -- check` from the repository root.
  - After any hand edit to the config, set `ConfigVersion` to today's date and run `format`. The editor does both when it saves.
- **Commits.**
  - Use Scoped Commits (`<scope>: <description>`), for example `cards: retire card 17` or `editor: show the card count`.
  - Never add co-author trailers.
