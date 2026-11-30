# Контекст проекта SmartSwitcher (v4)

## Архитектура и ключевые особенности
- **Двухуровневое автопереключение (`SwitcherEngine.cs`, `LanguageDetector.cs`, `DictionaryProvider.cs`):**
  - Мгновенное переключение на лету без пробела (`AnalyzePartial` от 5 символов по префиксным индексам обоих словарей и невозможным кластерам — например `Ыьфке` → `Smart` прямо при вводе `SmartSwitcher`).
  - Классическое переключение на границе слова по частотному словарю (~48.5k RU / ~38k EN), биграммам/триграммам, безусловному `e` → `у` и ретроактивному исправлению однобуквенных предлогов по следующему слову (`d ljvt` → `в доме`).
  - Инверсный `CapsLock` (`пРИВЕТ → Привет`, `gHBDTN → Привет`), смена регистра выделения (`Alt+Pause`), умные трюки и Ёфикатор (106 000+ пар).
- **Дизайн Claude Atelier (`PaletteCatalog.cs`, `Dashboard.razor`, `Shared/SubscreenHeader.razor`, `Views/*`):**
  - 8 палитр в светлом и тёмном вариантах с контрастными акцентами на переключателях, кнопках, эмблеме, иконке окна и уведомлениях.
  - Плавный `РУ / EN` индикатор у курсора (`CaretBadgeService.cs`) и кастомные уведомления (`AtelierToastService.cs`) на базе общего `LayeredOverlayForm` (`UpdateLayeredWindow` `ULW_ALPHA`).
  - Масштабирование окна под системный DPI Windows (`Application.SetHighDpiMode(PerMonitorV2)` + `GetDpiForSystem()`).
- **Хранение и экспорт:**
  - Профиль `%APPDATA%\SmartSwitcher\settings.json` (`SchemaVersion = 4`) и переносимый формат `.ssconfig` (`SmartConfigSerializer.cs`, `ConfigFileDialogService.cs`).
