# Security policy · Политика безопасности

## Supported versions

Security fixes are made for the latest published SvoRay release only. SvoRay updates itself
(it checks GitHub every 6 hours and offers the new version), so staying current takes one click.

| Version | Supported |
| --- | --- |
| The [latest release](https://github.com/ValenokMC/SvoRay/releases/latest) | Yes |
| Any older release | No — update first |

What was reviewed before publishing and which risks remain: [docs/SECURITY_AUDIT.md](docs/SECURITY_AUDIT.md)
(in Russian). The release pipeline builds without write tokens and publishes only from the
`release` branch; cores are pinned by version and SHA-256 in `build/cores.json`.

## Report a vulnerability privately

Do not open a public issue and do not include exploit details in Discussions or Telegram.

Use GitHub's private channel:
[Report a vulnerability](https://github.com/ValenokMC/SvoRay/security/advisories/new).

Include:

- the affected SvoRay version and Windows version;
- the smallest reproducible sequence of actions;
- the security impact;
- logs or screenshots only after removing subscription URLs, server links (`vless://`,
  `freeturn://` and the like), UUIDs, passwords, FreeTurn Client IDs and server addresses.

If you cannot use GitHub, contact [@SupporBiBot](https://t.me/SupporBiBot?start=svoray) and ask for a private
security contact without sending technical details or credentials in the first message.

## Сообщить об уязвимости

Не создавайте публичный issue и не публикуйте детали эксплуатации. Используйте приватный раздел
[GitHub Security Advisories](https://github.com/ValenokMC/SvoRay/security/advisories/new). Укажите
версию SvoRay и Windows, минимальные шаги воспроизведения и возможные последствия. Перед отправкой
удалите из логов и скриншотов ссылки подписок и серверов, UUID, пароли, Client ID FreeTurn и
адреса серверов. Исправления выходят только для последней версии — SvoRay обновляется сам, поэтому
сначала обновитесь и проверьте, воспроизводится ли проблема.

SvoRay is maintained by one person in spare time. Reports are reviewed as availability allows;
please do not disclose an unresolved vulnerability publicly while a fix is being prepared.
