# SmartSwitcher

Умный автоматический переключатель раскладки клавиатуры (`РУ ↔ EN`) для Windows 10/11 — современная оффлайн-альтернатива Punto Switcher в стиле **Claude Atelier**, построенная на **C# / .NET 10 + Photino.Blazor + Fluxor**. Работает полностью локально без телеметрии и сетевых запросов.

<p align="center">
  <table>
    <tr>
      <td align="center">
        <img src="docs/screenshots/home-light.jpg" alt="SmartSwitcher — Светлая тема" width="320" /><br/>
        <sub><b>Главный экран · Светлая тема</b></sub>
      </td>
      <td align="center">
        <img src="docs/screenshots/home-dark.jpg" alt="SmartSwitcher — Тёмная тема" width="320" /><br/>
        <sub><b>Главный экран · Тёмная тема</b></sub>
      </td>
    </tr>
  </table>
</p>

## Основные возможности

- **Автопереключение раскладки (`РУ ↔ EN`):** мгновенная конвертация как по границам слов, так и **на лету без нажатия пробела** (`Ыьфке` → `Smart`, `ghbdtn` → `привет`, `руддщ` → `hello`), умная обработка одиночной `e` → `у` и ретроактивное исправление соседних однобуквенных предлогов (`d ljvt` → `в доме`) на базе оффлайн-словарей (~48.5k RU, ~38k EN) и n-gram модели.
- **Умная коррекция, регистр и Ёфикатор:**
  - Автоисправление случайного `CapsLock` (`пРИВЕТ → Привет`, `gHBDTN → Привет`) с выключением клавиши CapsLock и защитой аббревиатур и `camelCase` (`API`, `URL`, `PDF`, `iPhone`).
  - Циклическая смена регистра выделенного текста (`ЗАГЛАВНЫЕ → строчные → Как в предложении`).
  - 7 умных трюков ввода (двойные заглавные `ПРивет → Привет`, промах мимо Shift `привет1 → привет!`, разрыв склеенных слов `сонатуБаха → сонату Баха`, скобки `9хорошо → (хорошо`, запятая/точка в чужой раскладке, частицы `почемуто → почему-то`) и исправление опечаток.
  - **Ёфикатор** (106 000+ однозначных пар `е → ё`) с сохранением омографов (`все/всё`, `небо`).
- **Интерфейс, индикация и приватность:**
  - 8 настраиваемых палитр **Claude Atelier** (светлая и тёмная темы), синхронизированный заголовок и иконка окна Windows 11, динамическая иконка трея и layered-уведомления.
  - Мини-индикатор `РУ / EN` у курсора, появляющийся при смене раскладки или окна и плавно исчезающий при наборе.
  - Автопауза в полях паролей/PIN, играх и IDE; исключения для слов (с автообучением при отмене) и программ; импорт/экспорт в единый профиль `.ssconfig`.

## Горячие клавиши

| Комбинация | Действие |
|---|---|
| `Shift` (короткое нажатие) | Мгновенное переключение раскладки системы |
| `2× Shift` / `Pause Break` | Отмена последнего переключения с автообучением или ручная конвертация слова/выделения |
| `LShift + RShift` | Пауза / возобновление работы переключателя |
| `Alt + Pause` *(настраивается)* | Циклическая смена регистра выделенного текста |

## Экраны настроек

<p align="center">
  <table>
    <tr>
      <td align="center">
        <img src="docs/screenshots/keys.jpg" alt="Клавиши и регистр" width="250" /><br/>
        <sub><b>Клавиши и регистр</b></sub>
      </td>
      <td align="center">
        <img src="docs/screenshots/exceptions.jpg" alt="Исключения" width="250" /><br/>
        <sub><b>Исключения</b></sub>
      </td>
      <td align="center">
        <img src="docs/screenshots/palettes.jpg" alt="Палитры и звук" width="250" /><br/>
        <sub><b>Палитры и звук</b></sub>
      </td>
    </tr>
  </table>
</p>

## Установка и запуск

- **Готовый автономный билд:** запустите `start.bat` (или установите в `%LOCALAPPDATA%\Programs\SmartSwitcher` с ярлыком и автозапуском через `scripts/install.ps1`).
- **Сборка и тестирование из исходников (`.NET 10 SDK`):**

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"

dotnet test SmartSwitcher.slnx -c Release
powershell -ExecutionPolicy Bypass -File scripts/run_benchmark.ps1
dotnet publish src/SmartSwitcher.App/SmartSwitcher.App.csproj -c Release -r win-x64 --self-contained true -o dist
powershell -ExecutionPolicy Bypass -File scripts/install.ps1
```

## Архитектура

- `src/SmartSwitcher.Core` — чистая библиотека логики (`net10.0` без Win32/UI-зависимостей): маппинг раскладок, оффлайн-словари, n-gram детектор, Ёфикатор, коррекция CapsLock/опечаток и сериализация настроек.
- `src/SmartSwitcher.App` — десктопное приложение (`net10.0-windows`): `Photino.Blazor`, `Fluxor`, низкоуровневые Win32-хуки (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`), `SendInput` и layered-оверлеи.
- `tests/SmartSwitcher.Core.Tests` — 167+ юнит-тестов и бенчмарк точности на корпусах RU/EN.
