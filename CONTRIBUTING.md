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
bot does the same on its own.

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
только с вымышленными серверами. PR — в `main`, релизы выходят из ветки `release`. Комментарии в коде и сообщения
коммитов пишутся по-английски. Не добавляйте в Git пользовательские настройки, логи, базы,
подписки, собранные файлы или локальные рабочие каталоги.
