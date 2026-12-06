# Contributing to SvoRay · Участие в разработке

Thank you for helping make SvoRay simpler and safer. Спасибо за помощь проекту.

## Before you start

- Use [Discussions](https://github.com/ValenokMC/SvoRay/discussions) for usage questions.
- Search existing [issues](https://github.com/ValenokMC/SvoRay/issues) before opening a bug or
  feature request.
- Never post a subscription URL, profile link, UUID, password, server address, or the complete
  `%LOCALAPPDATA%\SvoRay` directory.
- For vulnerabilities, follow [SECURITY.md](SECURITY.md) instead of opening a public issue.

Перед началом проверьте существующие issues и Discussions. Никогда не публикуйте ссылку подписки,
профиль, UUID, пароль, адрес сервера или всю папку `%LOCALAPPDATA%\SvoRay`. Об уязвимостях
сообщайте по инструкции [SECURITY.md](SECURITY.md).

## Development setup

SvoRay targets Windows 10/11 and .NET 10. The installer build also requires Inno Setup 6.

```powershell
dotnet restore .\src\ServiceLib.Tests\ServiceLib.Tests.csproj
dotnet test --project .\src\ServiceLib.Tests\ServiceLib.Tests.csproj -c Release
```

To build the installer (the components pinned in `build/cores.json` are downloaded and checked):

```powershell
.\build\BuildInstaller.ps1 -Version 0.6.5
```

Before a release, run the gate the release workflow runs: `.\build\Verify-Build.ps1 -Version 0.6.5`.
To bump a core by hand, change its version, URL and SHA-256 in `build/cores.json`; the core update
bot does the same on its own (see "Branches and releases").

Do not commit anything from `dist`, local configuration, logs, databases, subscriptions, or
assistant workspaces.

## Project conventions

- Keep code comments and commit messages in English.
- Keep the simple interface and user-facing project documentation available in both Russian and
  English.
- Add every SvoRay UI string to the paired resource files; do not hard-code it in XAML or C#.
- Preserve the complete v2rayN interface unless a change is required for the focused SvoRay flow.
- Treat subscription data and response headers as untrusted input.
- Prefer a small, focused pull request with tests over a broad rewrite.
- When a change is visible to users, update `CHANGELOG.md` (Unreleased) and the matching page of
  the user guide in `docs/guide/ru` and `docs/guide/en`. Use the words the interface uses
  (`src/ServiceLib/Resx/ResUI.ru.resx` and `ResUI.resx`).
- Screenshots in `docs/images` must use made-up demo data: no real server names, addresses,
  subscription names or links, Client IDs or traffic figures. Keep them as optimised PNG at the
  default window size (560×780).

## Branches and releases

Development happens on `main`; every pull request targets `main`. Releases are cut from the
`release` branch by the release workflow, never from `main` directly. The release page text comes
from `docs/RELEASE_NOTES_<version>_RU.md` when it exists, otherwise from that version's CHANGELOG
section; the structure to follow is in [docs/release-notes-template.md](docs/release-notes-template.md).

Two bots ship to `release` by themselves. Each puts its change on a bot branch from `release`, runs
the full gate (`build/Verify-Build.ps1`) and CI there, fast-forwards `release` and releases exactly
that commit as the next patch version; a red check releases nothing and opens an issue naming the
step. A release that fails is retried by the next run while `release` carries a version no release
has shipped. The same goes for a person merging `main` into `release`: that merge is the decision
to ship, and the next bot run releases it (or run Release by hand at once). Moving `release` and
releasing happen under one lock shared with the release workflow. Release never releases a
commit that is already in the latest release (a bot that finds its commit shipped by someone else
just goes on), nor one that only adds the last release's CHANGELOG record, unless you give a
version.

After every release, the release workflow brings the released CHANGELOG section and core pins to
`main` as a pull request from `bot/release-sync-<version>` and merges it itself once the CI it
dispatched passes on that commit (a warning in the run and the open pull request mean it could
not). `main`'s protection counts only the pull request's own `pull_request` CI run, and one opened
by the workflow token waits for approval: the bots approve it through the API, wait for it and then
merge, so nobody has to press "Approve workflows". A failed CI run gets one rerun of its failed
jobs before the release bot gives up.

- `core-update.yml` (every 6 hours): a new Xray, sing-box or FreeTurn client (free-turn-proxy)
  release that has stood for 48 hours. The FreeTurn client only moves within its pinned major
  version (5.x to 5.y); the gate runs its `-h` offline and fails if the help lacks a flag SvoRay
  passes (`build/Test-FreeTurnClient.ps1`). A new major version is never shipped by the bot: it
  opens one issue, "FreeTurn client <major>.x is out and needs SvoRay changes", updated when a newer
  release of that major version appears. Adapt SvoRay and pin it in `build/cores.json` by hand;
  closing the issue silences it for that major version.
- `upstream-sync.yml` (weekly): a new v2rayN release that has stood for 48 hours is replayed onto
  `src/` of `release` and of `main` with `git apply -3`. It counts as clean when that finishes with
  no conflicting file and no rejected hunk and changes `src/`; upstream lines merged three-way next
  to SvoRay's own, without an overlap, are clean too, and the gate and CI still have to pass. Only a
  replay that is clean on `release` ships by itself, with a CHANGELOG line in English and Russian.
  Once the release is out, `main` gets the same replay (if it is clean and passes the gate there
  too) as a pull request from `bot/upstream-<version>-follow`, which the bot merges once CI passes
  on it and then runs CI on `main` (auto-merge is off in this repository, so the bot waits for CI
  itself, and `main`'s protection still decides). Anything else waits for a person: a clean `main`
  whose version did not ship goes to `bot/upstream-<version>` with an issue to review, conflicts go
  to Claude Code on `bot/upstream-<version>-claude` with an issue for review (when the repository
  has `CLAUDE_CODE_OAUTH_TOKEN`), and hunks that did not apply go to an issue with the patch. A merge
  Claude resolved is never released by the bot.

## Pull requests

1. Explain the user problem and the chosen behavior.
2. Link the related issue when one exists.
3. Add or update tests for behavior changes.
4. Run the Release test suite.
5. Check the diff for credentials, subscription data, generated files, and unrelated changes.
6. Complete the pull request checklist.

By contributing, you agree that your changes are licensed under GPL-3.0, the same license as the
project.

---

## Коротко по-русски

Сначала опишите задачу в issue или Discussions. Делайте небольшие изменения, добавляйте тесты,
сохраняйте парные ресурсы RU/EN и запускайте Release-тесты перед PR. Если меняется то, что видит
пользователь, обновите CHANGELOG и страницу руководства в `docs/guide` (RU и EN); скриншоты —
только с вымышленными серверами. PR — в `main`, релизы выходят из ветки `release`. Новые ядра,
минорные версии клиента FreeTurn и чистые обновления v2rayN боты выпускают сами; новая мажорная
версия клиента FreeTurn открывает issue и ждёт человека; обновление v2rayN с конфликтами ждёт проверки
человеком. Комментарии в коде и сообщения коммитов пишутся по-английски. Не добавляйте в Git пользовательские настройки, логи, базы,
подписки, собранные файлы или локальные рабочие каталоги.
