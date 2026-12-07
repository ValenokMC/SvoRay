# SvoRay 0.8.5

При включённом Kill Switch можно разрешить SSH к своему VPN-серверу. Остальное работает как в
[0.8.4](https://github.com/ValenokMC/SvoRay/releases/tag/v0.8.4).

## Kill Switch: SSH к VPN-серверу

- Kill Switch пускает другие программы к адресу VPN-сервера только на порт самого сервера и на
  порты 80 и 443. Если сервер ваш и вы заходите на него по SSH, такое подключение не проходило.
- Новый переключатель **SSH к VPN-серверу** в **Сеть → Kill Switch → Ещё о Kill Switch** (виден,
  когда включены настройки для экспертов) разрешает ещё и SSH (порт 22) к адресу сервера.
- По умолчанию он выключен. Действует сразу, переподключаться не нужно. Остальные порты и все
  другие адреса остаются закрытыми.
- SSH к серверу идёт мимо VPN, в открытую: провайдер видит, что на адресе сервера работает SSH.
  Включайте, только если вам это нужно.

## Если вы пропустили 0.8.4

- Меню слева снова из одних значков, название раздела видно при наведении.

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
| `SvoRay-0.8.5-setup.exe` | Тот же установщик с номером версии |
| `SvoRay-0.8.5-win-x64.zip` | Portable-архив: ядра запустятся, только если папку могут менять одни администраторы |
| `SvoRay-0.8.5-source.zip` | Исходный код этой версии (GPL-3.0) |
| `SHA256SUMS.txt` | Контрольные суммы всех файлов |

Windows может показать SmartScreen «Неизвестный издатель», потому что у SvoRay нет платной
подписи кода. Нажмите «Подробнее» → «Выполнить в любом случае». Проверить файл:
`Get-FileHash .\SvoRay-setup.exe -Algorithm SHA256`, сумма должна совпасть с `SHA256SUMS.txt`.

## Проверено

- Автотесты, сборка и конфигурации ядер Xray и sing-box, как для каждой версии. Тесты проверяют,
  что порт 22 добавляется только при включённом переключателе и пропадает после выключения.
- **Не проверено вживую:** SSH к серверу при включённом Kill Switch. Если что-то перестало
  работать, напишите в [поддержку](https://github.com/ValenokMC/SvoRay/blob/main/SUPPORT.md).

<details>
<summary>In English</summary>

- Kill switch: a new expert switch, "SSH to the VPN server" (Network → Kill switch), also lets
  other programs reach the VPN server's address over SSH (TCP 22). Off by default; SSH then goes
  past the VPN in the open.

Full list: [CHANGELOG](https://github.com/ValenokMC/SvoRay/blob/main/CHANGELOG.md).
Guide: [docs/guide/en](https://github.com/ValenokMC/SvoRay/blob/main/docs/guide/en/README.md).

</details>
