# Instructions for agents

## Configuration

- Don't set default values of option classes (`*Options`) in code. Put the defaults in `appsettings.json` of the
  Host project, in the options' section, and keep the class properties without initializers (an empty string for a
  string is fine). Secrets such as API keys stay empty there and come from the environment or secrets.

## Code

- Tests go through the public API only: no `InternalsVisibleTo`. A knob a test needs is a real option or a
  constructor parameter.
- Test hosts don't watch their config files: `TestEnvironment` sets `DOTNET_hostBuilder__reloadConfigOnChange=false`
  before any test runs (guarded by `TestEnvironmentTests`). Each watcher costs an inotify instance on Linux, and the CI
  runner's limit of 128 was hit once the suite built that many hosts.
- Never write `= null!`, in entities or anywhere else. A reference navigation is `User?` (`WordLanguage?`, ...), a
  collection is `= []`, a required value is set by the constructor or an initializer.
- A public method returns a named type, not a tuple.
- `CancellationToken ct` is always the last parameter of a method, so no parameter with a default value (or any
  other parameter) follows it.
- Existing `.cs` files start with a UTF-8 BOM: keep it when editing them.

## Database

- The word dictionary is not a migration. `DictionarySync` applies `translations.json` and the other dictionary
  files at startup and skips the work when their hash is unchanged. When the sync starts to write a new column,
  raise `SyncFormat` (it is part of the hash), otherwise an unchanged file is not synced again.
- Topics (LAN-62) are situations (cafe, hotel...) from `topics.json`: a stable key (`name`), an `order`, `enabled` and a
  name per interface language. The words of a topic are in `wordTopics.json`, which `tools/tag_word_topics.py` rebuilds
  from a local model's answers and `tools/wordTopicOverrides.json` (manual fixes win). Edit the overrides, not
  `wordTopics.json`, or the next run loses the change. A topic removed from the file is deleted with its word links and
  the users' selections: disable it (`"enabled": false`) to keep them.
- Never edit a migration that was applied anywhere: its id changes if it is regenerated, and a database that has
  it fails with "relation already exists". Add a new migration instead. Generate with
  `dotnet ef migrations add <Name> --startup-project ../Laraue.Apps.LearnLanguage.Host` from the DataAccess folder.
- Keep migrations small: `MigrationSizeTests` guards the memory a migration needs (the production container is
  small).
- The integration tests use the local Postgres database `learn_language_tests` (see the test `appsettings.json`).

## Telegram

- Callback data is at most 64 bytes. Routes for POST callbacks are sent with a `"1 "` prefix
  (`new CallbackRoutePath(route, RouteMethod.Post)`), a test must do the same.
- Callbacks are stateless: state between steps (a selection, a page) goes to the database or to the callback
  data, not to memory.
- Use the library's paging (`AddPaginationButtons`) with translated "Previous" and "Next" captions.
- Rich messages (`EditRichMessageAsync`, the leaderboard, achievements, alphabet) take Telegram's rich HTML. Only
  the tags in the Bot API's "Rich HTML style" list work. A table cell takes inline formatting only, so there is
  no `<p>` in it. `<br>` is not in the list either, but the leaderboard puts a player's title on a second line of
  the name cell with it (check how Telegram renders it before using it elsewhere).
  Screen titles are plain text, not `<h3>`.

## Translations

- Interface languages: en, ru, ar, fa, uz. A string lives in `Resources/<Name>.resx` plus one file per language,
  and in the hand-written `<Name>.Designer.cs`. A new key goes to all of them.
- Strings written without a native speaker (ar, fa, uz) are marked for a native check in the PR.
- Russian says "квиз" for a quiz (not "тест") and addresses the user as "вы". Don't use "story" and "text" for
  the same thing on one screen.
- Don't put a number before a plural noun that can't agree with it ("1 days", "1 quizzes"): write "Days in a
  row: 3". Russian, Arabic and Persian plurals are the reason.
- Keep the legend or a list of labels one per line, and keep sentences without hard line breaks.

## Metrics

- Event counters (`LearnLanguageMetrics`) are recorded after the row is saved. State that must survive a restart
  (how many users, how many texts) is a gauge read from the database in `LearnLanguageStateMetrics`. Every label
  has a few values: never a user, word or quiz id.

## AI texts (LAN-55)

- DeepSeek's OpenAI-compatible `chat/completions` API. Locally `deepseek-flash`, in production
  `deepseek-v4-pro`. The key comes from the environment or `appsettings.Development.json` (gitignored, it also
  holds the Telegram token: never print or commit it). The feature is off unless `DeepSeek:Enabled` is `true`;
  `DeepSeek:UnlimitedTexts` lifts the one-text-a-day limit for development.
- Thinking is sent explicitly as disabled (it is on by default); `temperature` is sent only without thinking and
  `reasoning_effort` only with it.
- The prompt keeps everything fixed first and the genre and words last, for the provider's context cache. Each
  word goes with its part of speech, translation and English meaning from the app, so the model doesn't guess.
- No validation and no retry of the model's text, by decision. A failed call (or an answer cut off at the token
  limit, `finish_reason: length`) stores nothing and doesn't use the day up. Failures are counted in
  `learnlanguage.texts.failed` by reason.
- The generator is built for every host, so its `HttpClient` setup must work without a `DeepSeek` section.
- The menu button is shown when the user has a text or the 10 words for one, and then for good
  (`users.texts_unlocked_at`).
- Days and the 24 hours of the word pool are UTC.
