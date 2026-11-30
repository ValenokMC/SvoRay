# Шаблон заметок к релизу · Release notes template

Как устроена страница релиза SvoRay и что в неё писать.

## Откуда берутся заметки

Workflow `release.yml` вызывает `build/Get-ReleaseNotes.ps1 -Version X.Y.Z`:

1. Если есть **`docs/RELEASE_NOTES_X.Y.Z_RU.md`**, он публикуется **как есть** — целиком, с
   заголовком. Так выходят обычные релизы: заметки пишутся по-русски, для пользователей.
2. Если файла нет (например, релиз бота с новыми ядрами), берётся раздел `## X.Y.Z` из
   `CHANGELOG.md` (по-английски) и добавляется строка «SvoRay offers this update by itself.
   Installer checksums: `SHA256SUMS.txt`.»

Этот файл (`docs/release-notes-template.md`) скрипт не читает: имя не совпадает с
`RELEASE_NOTES_<версия>_RU.md`. Скопируйте блок ниже в `docs/RELEASE_NOTES_X.Y.Z_RU.md` и
заполните.

Пример заполненного шаблона — заметки к 0.7.0: [RELEASE_NOTES_0.7.0_RU.md](RELEASE_NOTES_0.7.0_RU.md).

## Правила

- Пишите для пользователя: что изменилось **для него**, словами интерфейса (`ResUI.ru.resx`).
  Технические подробности — в CHANGELOG.
- Первый абзац — 2–3 строки: главное в этой версии.
- Разделы — по темам, не по коммитам. 3–6 разделов, в каждом 1–4 пункта.
- Что не проверено вживую — так и написать в «Проверено».
- Никаких адресов серверов, ссылок подписок, Client ID, путей с этого компьютера.
- Скриншоты — только с демо-данными (см. `docs/images`, CONTRIBUTING).

## Шаблон

```markdown
# SvoRay X.Y.Z

<Главное в двух-трёх строках: что стало лучше и для кого.> Всё остальное — как в
[X.Y.(Z-1)](https://github.com/ValenokMC/SvoRay/releases/tag/vX.Y.(Z-1)).

## <Тема 1, например «Игровой режим»>

- <Что изменилось, с точки зрения пользователя. Где это в окне: раздел → группа → кнопка.>
- <Ещё пункт.>

## <Тема 2>

- <…>

## Исправлено

- <Что раньше работало не так и как теперь.>

## Если вы пропустили X.Y.(Z-1)

- <1–3 главных пункта прошлой версии, для тех, кто обновляется через одну.>

## Как обновиться

- **С 0.6.5 и новее:** SvoRay сам предложит обновиться — окном или уведомлением из трея. Проверить
  сразу: **Приложение → Обновления → Обновление SvoRay**.
- **С 0.5.x–0.6.4:** нажмите кнопку обновления в окне SvoRay.
- **С 0.4.x и раньше:** скачайте
  [SvoRay-setup.exe](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe)
  и запустите поверх установленной версии. Настройки, подписки и серверы сохранятся.

Как пользоваться новым: [руководство](https://github.com/ValenokMC/SvoRay/blob/main/docs/guide/ru/README.md).

## Какой файл скачать

| Файл | Для чего |
| --- | --- |
| `SvoRay-setup.exe` | Установщик последней версии — **берите его** |
| `SvoRay-X.Y.Z-setup.exe` | Тот же установщик с номером версии |
| `SvoRay-X.Y.Z-win-x64.zip` | Portable-архив: ядра запустятся, только если папку могут менять одни администраторы |
| `SvoRay-X.Y.Z-source.zip` | Исходный код этой версии (GPL-3.0) |
| `SHA256SUMS.txt` | Контрольные суммы всех файлов |

Windows может показать SmartScreen «Неизвестный издатель»: у SvoRay нет платной подписи кода.
«Подробнее» → «Выполнить в любом случае». Проверить файл:
`Get-FileHash .\SvoRay-setup.exe -Algorithm SHA256` — сумма должна совпасть с `SHA256SUMS.txt`.

## Проверено

- <Тесты, сборка, конфиги ядер.>
- <Что проверено вживую и что нет.> Если что-то перестало работать — напишите в
  [поддержку](https://github.com/ValenokMC/SvoRay/blob/main/SUPPORT.md).

<details>
<summary>In English</summary>

<Two or three lines: the main changes. Full list: [CHANGELOG](https://github.com/ValenokMC/SvoRay/blob/main/CHANGELOG.md).
Guide: [docs/guide/en](https://github.com/ValenokMC/SvoRay/blob/main/docs/guide/en/README.md).>

</details>
```
