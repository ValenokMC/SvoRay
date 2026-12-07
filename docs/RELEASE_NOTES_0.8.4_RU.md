# SvoRay 0.8.4

Меню слева снова состоит из одних значков: ровный столбик без подписей разной длины. Остальное
работает как в [0.8.3](https://github.com/ValenokMC/SvoRay/releases/tag/v0.8.3).

## Меню слева

- **Только значки.** Каждый раздел — значок в одинаковом квадрате. Наведите на значок, и появится
  название раздела.
- Подписи под значками из 0.8.3 убраны: они рисовались не тем шрифтом, а из-за разной длины слов
  столбик выглядел неровно.
- Меню стало уже, и страницам досталось немного больше места.

## Если вы пропустили 0.8.3

- **«Авто (самый быстрый)»** переходит на запасной сервер за секунды, без переподключения, и
  раньше замечает, что сервер перестал отвечать.
- В игровом режиме видно, где SvoRay нашёл игры, и папку можно открыть кнопкой.

## Как обновиться

- **С 0.6.5 и новее:** SvoRay сам предложит обновиться, окном или уведомлением из трея.
  Проверить сразу можно в **Приложение → Обновления → Обновление SvoRay**.
- **С 0.5.x–0.6.4:** нажмите кнопку обновления в окне SvoRay.
- **С 0.4.x и раньше:** скачайте
  [SvoRay-setup.exe](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe)
  и запустите его поверх установленной версии.

Настройки, подписки и серверы сохраняются. Как пользоваться SvoRay:
[руководство](https://github.com/ValenokMC/SvoRay/blob/main/docs/guide/ru/README.md).

## Какой файл скачать

| Файл | Для чего |
| --- | --- |
| `SvoRay-setup.exe` | Установщик последней версии — **берите его** |
| `SvoRay-0.8.4-setup.exe` | Тот же установщик с номером версии |
| `SvoRay-0.8.4-win-x64.zip` | Portable-архив: ядра запустятся, только если папку могут менять одни администраторы |
| `SvoRay-0.8.4-source.zip` | Исходный код этой версии (GPL-3.0) |
| `SHA256SUMS.txt` | Контрольные суммы всех файлов |

Windows может показать SmartScreen «Неизвестный издатель», потому что у SvoRay нет платной
подписи кода. Нажмите «Подробнее» → «Выполнить в любом случае». Проверить файл:
`Get-FileHash .\SvoRay-setup.exe -Algorithm SHA256`, сумма должна совпасть с `SHA256SUMS.txt`.

## Проверено

- Автотесты и сборка, как для каждой версии.
- **Не проверено вживую:** новое меню в светлой и тёмной теме. Если что-то выглядит не так,
  напишите в [поддержку](https://github.com/ValenokMC/SvoRay/blob/main/SUPPORT.md).

<details>
<summary>In English</summary>

- The navigation rail shows icons only, in even squares; hover an icon for the section's name.
  The short names under the icons from 0.8.3 are gone.

Full list: [CHANGELOG](https://github.com/ValenokMC/SvoRay/blob/main/CHANGELOG.md).
Guide: [docs/guide/en](https://github.com/ValenokMC/SvoRay/blob/main/docs/guide/en/README.md).

</details>
