<div align="center">

<img src="assets/social-preview-ru.png" alt="SvoRay — VPN-клиент для Windows в одну кнопку" width="960">

# SvoRay

**VPN-клиент для Windows: вставьте свою подписку, выберите сервер, нажмите одну кнопку.**<br>
Построен на открытом [v2rayN](https://github.com/2dust/v2rayN) с ядрами Xray и sing-box — простое
окно на русском и английском вместо десятков настроек.

[![Релиз](https://img.shields.io/github/v/release/ValenokMC/SvoRay?style=flat-square&logo=github&label=%D1%80%D0%B5%D0%BB%D0%B8%D0%B7&color=1f6feb)](https://github.com/ValenokMC/SvoRay/releases/latest)
[![Загрузки](https://img.shields.io/github/downloads/ValenokMC/SvoRay/total?style=flat-square&logo=github&label=%D0%B7%D0%B0%D0%B3%D1%80%D1%83%D0%B7%D0%BA%D0%B8&color=2ea043)](https://github.com/ValenokMC/SvoRay/releases)
[![CI](https://github.com/ValenokMC/SvoRay/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/ValenokMC/SvoRay/actions/workflows/ci.yml)
[![Последнее изменение](https://img.shields.io/github/last-commit/ValenokMC/SvoRay?style=flat-square&label=%D0%BE%D0%B1%D0%BD%D0%BE%D0%B2%D0%BB%D1%91%D0%BD&color=6e7681)](https://github.com/ValenokMC/SvoRay/commits/main)
[![Лицензия](https://img.shields.io/badge/лицензия-GPL--3.0-fd7e14?style=flat-square)](LICENSE)
[![Windows](https://img.shields.io/badge/Windows_10%2F11-x64-0078D4?style=flat-square)](#установка)

[**Скачать SvoRay для Windows →**](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe)<br>
<sub>Windows 10/11 x64 · бесплатно · без регистрации</sub>

**Русский** · [English](README.md) · [Руководство](docs/guide/ru/README.md) · [Изменения](CHANGELOG.md) · [Поддержка](SUPPORT.md)

</div>

---

> Своих серверов у SvoRay нет. Он подключается к подписке или серверу, которые дал **ваш**
> провайдер VPN, и ничего не продаёт.

<p align="center">
  <img src="docs/images/ru/hero.png" alt="Главная SvoRay в тёмной и светлой теме" width="820">
</p>

## Возможности

- **Одна кнопка.** Большая кнопка питания, выбор сервера и пинг — на одном экране.
- **TUN или Прокси.** Весь трафик компьютера через VPN — или только браузеры через системный
  прокси.
- **Подписки обновляются сами.** «Авто (самый быстрый)» держит самый быстрый сервер подписки и
  уходит с упавшего. Несколько подписок сразу, остаток трафика и срок, QR-код, чтобы
  поделиться. Отдельные серверы `vless://`, `hysteria2://` и другие, WireGuard и Cloudflare WARP.
- **Игровой режим.** Игры из Steam, Epic, Battle.net, Riot и других лаунчеров идут напрямую с
  обычным пингом, Discord и браузер — через VPN. Список найденных игр виден.
- **Kill Switch.** Пока VPN включён, интернет работает только через него — ничего не утечёт при
  обрыве. Локальная сеть остаётся доступной.
- **Маршрутизация.** Правила с сервера (формат Happ), свой список доменов и «Набор для РФ» —
  банки и госуслуги открываются напрямую.
- **Обход блокировок.** Фрагментация TLS, маскировка отпечатка и FreeTurn — подключение через
  звонки ВК, когда мобильный оператор пускает только сайты из белого списка.
- **Удобно каждый день.** Тема светлая, тёмная или «Как в Windows» (по умолчанию), свой акцентный
  цвет и размер шрифта, запуск
  вместе с Windows без UAC, обновление из релизов GitHub с проверкой SHA-256.
- **Ничего не спрятано.** Полный интерфейс v2rayN — в один клик, в разделе «Классический v2rayN».

## Установка

1. Скачайте [**SvoRay-setup.exe**](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe)
   — ссылка всегда ведёт на последнюю версию.
2. Запустите и разрешите изменения на компьютере.
3. Если Windows покажет **SmartScreen** «Неизвестный издатель» — нажмите **«Подробнее» →
   «Выполнить в любом случае»**. У SvoRay нет платной подписи кода; проверить файл можно по
   `SHA256SUMS.txt` из того же релиза.
   Windows на ARM64 не поддерживается: установщик откажется, потому что драйвер TUN только для x64.
   Если антивирус удаляет `xray.exe` или `sing-box.exe` (подключение тогда не запускается),
   добавьте папку SvoRay в исключения антивируса и переустановите программу.
4. SvoRay ставится в `Program Files` и запускается **от имени администратора**: это нужно режиму
   TUN и Kill Switch.

Обновляется SvoRay сам — спросит, когда выйдет новая версия. Подробно — в главе
[Установка, обновление и удаление](docs/guide/ru/install.md).

## Быстрый старт

1. Скопируйте ссылку подписки от провайдера (`https://…`) или ссылку на сервер (`vless://…`).
2. Вставьте её на Главной в поле «Ссылка подписки или профиль» и нажмите **«Импортировать»**.
3. Выберите режим: **TUN** (весь компьютер, по умолчанию) или **Прокси** (браузеры).
4. Нажмите **кнопку питания** — «VPN включён».
5. Нажмите **«Пинг»**: при включённом VPN SvoRay проверит, что трафик идёт через сервер, и покажет
   страну выхода.

## Руководство

Пошагово, с картинками: **[docs/guide/ru](docs/guide/ru/README.md)**

| | |
| --- | --- |
| [Установка и обновление](docs/guide/ru/install.md) | [Игровой режим](docs/guide/ru/game-mode.md) |
| [Первое подключение](docs/guide/ru/first-connection.md) | [Kill Switch](docs/guide/ru/kill-switch.md) |
| [Прокси или TUN](docs/guide/ru/connect.md) | [Маршрутизация](docs/guide/ru/routing.md) |
| [Серверы и пинг](docs/guide/ru/servers.md) | [Сеть и Обход блокировок](docs/guide/ru/network-bypass.md) |
| [Подписки](docs/guide/ru/subscriptions.md) | [FreeTurn](docs/guide/ru/freeturn.md) |
| [Настройки приложения](docs/guide/ru/settings.md) | [Журнал и поддержка](docs/guide/ru/log-support.md) |
| **[Неполадки и частые вопросы](docs/guide/ru/faq.md)** | |

<p align="center">
  <img src="docs/images/ru/servers-dark.png" alt="Раздел «Серверы»" width="270">
  <img src="docs/images/ru/routing-games-dark.png" alt="Игровой режим: найденные игры" width="270">
  <img src="docs/images/ru/app-light.png" alt="Раздел «Приложение» в светлой теме" width="270">
</p>

## Безопасность и приватность

- **Ваши данные остаются у вас.** Подписки, серверы и настройки лежат в `%LOCALAPPDATA%\SvoRay`.
  Телеметрии нет. В сеть SvoRay обращается только для работы: ваш сервер, загрузка подписок и
  правил, проверки задержки и страны выхода, проверка новых версий на GitHub.
- **Никому не отправляйте** эту папку, ссылку подписки или ссылку сервера — в них ваши ключи.
- **Ядра Xray и sing-box** SvoRay ставит сам, в закреплённых и проверенных версиях, и запускает
  только из папки, которую могут менять одни администраторы.
- **Обновления** скачиваются только из релизов этого репозитория и проверяются по SHA-256.
- **SvoRay не делает вас анонимным** — он направляет трафик через выбранный вами сервер.
  Насколько ему можно доверять, зависит от владельца сервера.

Что проверялось перед публикацией: [docs/SECURITY_AUDIT.md](docs/SECURITY_AUDIT.md). Уязвимости —
[приватно](SECURITY.md).

## Поддержка

- Вопросы по серверу, подписке, оплате — к вашему провайдеру.
- Ошибка в SvoRay — [сообщение об ошибке](https://github.com/ValenokMC/SvoRay/issues/new?template=bug_report.yml)
  (сначала уберите адреса серверов и ссылки).
- Вопрос «как сделать» — [Обсуждения](https://github.com/ValenokMC/SvoRay/discussions).
- Без аккаунта GitHub — [Telegram: @SupporBiBot](https://t.me/SupporBiBot?start=svoray).

Подробно — в [SUPPORT.md](SUPPORT.md).

## Благодарности

SvoRay стоит на плечах открытых проектов:

- [**v2rayN**](https://github.com/2dust/v2rayN) — клиент, на котором построен SvoRay;
- [**Xray-core**](https://github.com/XTLS/Xray-core) и [**sing-box**](https://github.com/SagerNet/sing-box) — ядра, которые проводят трафик;
- [**free-turn-proxy**](https://github.com/hackdiaz-dev/free-turn-proxy) — клиент FreeTurn;
- [**Microsoft Edge WebView2**](https://www.nuget.org/packages/Microsoft.Web.WebView2) — окно входа во ВКонтакте для FreeTurn.

Полный список и лицензии — в [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Для разработчиков

Сборка, тесты и правила — в [CONTRIBUTING.md](CONTRIBUTING.md). Коротко: нужны .NET SDK 10 и
Inno Setup 6, установщик собирает `.\build\BuildInstaller.ps1`. Релизы выпускаются из ветки
`release`, разработка идёт в `main`.

## Лицензия

[GPL-3.0](LICENSE), как и у v2rayN. Исходный код каждой версии приложен к её релизу.

> ⭐ Если SvoRay вам пригодился, поставьте звезду — так его найдут другие, без рекламы.
