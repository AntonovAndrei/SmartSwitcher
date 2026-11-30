# AGENTS.md — SmartSwitcher

> **Purpose:** Smart automatic RU ↔ EN keyboard layout switcher for Windows (word-boundary & live mid-word detection, typo & CapsLock repair, selection case cycling, 106k+ Russian Ё-ficator, Claude Atelier UI with 8 Light/Dark palettes, layered notifications & caret indicator).
> **Language with user:** Russian (Русский).

## Tech Stack
- **Language / Runtime:** C# / **.NET 10** (`net10.0` for Core & Tests, `net10.0-windows` for App)
- **Desktop UI:** `Photino.Blazor` `4.0.13` (WebView2 native desktop host, DPI-scaled compact tray utility window via `Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)`)
- **State Management:** `Fluxor.Blazor.Web` `6.11.0`
- **Windows Integration:** Win32 P/Invoke (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`, `SendInput`, `WM_INPUTLANGCHANGEREQUEST`, `GetGUIThreadInfo`, `UpdateLayeredWindow` `ULW_ALPHA`, DWM titlebar sync & `WM_SETICON`), `System.Windows.Forms.NotifyIcon` (tray), `System.Windows.Automation`, Registry autostart (`HKCU\...\Run`), `EventWaitHandle` single-instance wake-up.

## Environment & CLI Commands
- **Installed App Location:** `%LOCALAPPDATA%\Programs\SmartSwitcher\SmartSwitcher.exe` (installed via `scripts\install.ps1` with Start Menu shortcut + `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\SmartSwitcher` autostart `--minimized`).
- **Standalone Release Binary:** `dist\SmartSwitcher.exe` (`--self-contained true`, launched via `start.bat`).
- **Development CLI:** `.NET 10 SDK` at `%USERPROFILE%\.dotnet` (or `%LOCALAPPDATA%\Microsoft\dotnet`):

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"

dotnet build SmartSwitcher.slnx
dotnet test SmartSwitcher.slnx
powershell -ExecutionPolicy Bypass -File scripts/run_benchmark.ps1
dotnet publish src/SmartSwitcher.App/SmartSwitcher.App.csproj -c Release -r win-x64 --self-contained true -o dist
powershell -ExecutionPolicy Bypass -File scripts/install.ps1
```

## Repository Layout
```
SmartSwitcher/
├── SmartSwitcher.slnx                      # Solution file
├── start.bat                               # Launcher for dist\SmartSwitcher.exe
├── run.ps1                                 # Source-run launcher
├── AGENTS.md                               # Agent instructions & invariants
├── CONTEXT.md                              # Project architecture & milestones
├── README.md                               # User documentation
├── src/
│   ├── SmartSwitcher.Core/                 # Pure .NET 10 library (zero Win32/UI dependencies)
│   │   ├── Resources/                      # Embedded offline .gz corpora (RU/EN dictionaries, Yo pairs, n-grams)
│   │   ├── Models/                         # AppSettings (SchemaVersion=4), SoundPreset, KeyboardLayout, SwitchEvent
│   │   ├── Layout/LayoutMapper.cs          # Exact bidirectional 66-char QWERTY <-> ЙЦУКЕН map
│   │   ├── Engine/
│   │   │   ├── DictionaryProvider.cs       # Frequency-ranked FrozenDictionary + sorted prefix lookup arrays
│   │   │   ├── NgramModel.cs               # Corpus-calibrated bigram + trigram log-likelihood & impossible clusters
│   │   │   ├── PasswordHeuristic.cs        # Password/code/URL heuristics
│   │   │   ├── LanguageDetector.cs         # Boundary + AnalyzePartial live mid-word detection & collisions
│   │   │   ├── SmartTricksEngine.cs        # 7 smart typing tricks
│   │   │   ├── TypoCorrector.cs            # Transposition typo fixer
│   │   │   ├── YoFicator.cs                # 106k+ unambiguous е->ё fixer
│   │   │   ├── CaseAndCapsEngine.cs        # Inverted CapsLock recovery & 3-state selection case cycler
│   │   │   └── SwitcherEngine.cs           # State machine, mid-word & boundary switching, Undo & auto-learning
│   │   └── Services/
│   │       ├── SettingsStore.cs            # JSON persistence at %APPDATA%\SmartSwitcher\settings.json
│   │       └── SmartConfigSerializer.cs    # Unified .ssconfig v1 export/import serializer
│   └── SmartSwitcher.App/                  # net10.0-windows Photino.Blazor + Fluxor + Win32
│       ├── Resources/app.ico               # Multi-resolution SmartSwitcher icon
│       ├── Program.cs                      # DI, DPI-scaled compact window, boot guard, WakeListener
│       ├── Theme/PaletteCatalog.cs         # 8 contrasting Light/Dark Claude Atelier palettes
│       ├── Win32/                          # Hook service, TextInjector, LayeredOverlayForm overlays, Tray, DWM, FileDialogs
│       ├── Store/                          # Fluxor state + SwitcherRuntimeBridge
│       └── Components/                     # Dashboard, Shared/SubscreenHeader, & Keys/Exceptions/Appearance/System views
├── scripts/
│   ├── install.ps1                         # Installs dist to %LOCALAPPDATA%\Programs\SmartSwitcher, shortcut & autostart
│   └── run_benchmark.ps1                   # 1,500+ RU/EN words & 120-phrase accuracy benchmark runner
└── tests/
    └── SmartSwitcher.Core.Tests/
        ├── TypingSimulator.cs              # Shared DictionaryFixture & physical-key typing simulator
        ├── EngineTests.cs                  # Core, tricks, CapsLock, case cycling, mid-word & serializer unit tests
        └── CorpusBenchmarkTests.cs         # Top 1,500 RU, top 1,500 EN & 120-phrase benchmarks
```

## Critical Invariants (Do Not Break)
1. **Hook self-injection loop prevention:** Every `SendInput` call MUST set `dwExtraInfo = NativeMethods.INJECTED_EXTRA_INFO`, and `KeyboardHookCallback` MUST ignore `info.dwExtraInfo == NativeMethods.INJECTED_EXTRA_INFO`.
2. **Never block the `WH_KEYBOARD_LL` callback:** All `SendInput`, layout switches, clipboard operations, and UI Automation (`IsPassword`) checks run asynchronously off the hook thread; printable keys typed during active injection are queued and replayed after layout finishes switching.
3. **Shift hotkey separation:** Single short `Shift` ONLY switches the system keyboard layout immediately; `DoubleShift` and `Pause/Break` perform selection conversion or Undo/last-word conversion; `LShift + RShift` toggles Pause.
4. **Verified layout switching:** `TextInjectorService.SwitchWindowLayout` targets `hwndFocus` + `topHwnd`, polls `GetWindowLayout`, and automatically falls back to `Alt+Shift`/`Ctrl+Shift`/`Win+Space` when needed.
5. **Per-pixel alpha overlays:** `CaretBadgeService` and `AtelierToastService` MUST use `Format32bppPArgb` bitmaps + `UpdateLayeredWindow` (`ULW_ALPHA`), never `TransparencyKey`.
