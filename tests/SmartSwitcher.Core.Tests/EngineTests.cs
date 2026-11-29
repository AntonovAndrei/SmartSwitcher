using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Layout;
using SmartSwitcher.Core.Models;
using SmartSwitcher.Core.Services;
using Xunit;

namespace SmartSwitcher.Core.Tests;

public sealed class DictionaryFixture
{
    public DictionaryProvider Dictionaries { get; } = new();
}

public sealed class EngineTests : IClassFixture<DictionaryFixture>
{
    private readonly DictionaryProvider _dict;
    private readonly AppSettings _settings = new();

    public EngineTests(DictionaryFixture fixture)
    {
        _dict = fixture.Dictionaries;
    }

    [Fact]
    public void Dictionaries_LoadedWithHighCoverage()
    {
        Assert.True(_dict.RussianWordCount > 40000);
        Assert.True(_dict.EnglishWordCount > 30000);
        Assert.True(_dict.YoPairCount > 50000);
    }

    [Theory]
    [InlineData("`qwertyuiop[]asdfghjkl;'zxcvbnm,.", "ёйцукенгшщзхъфывапролджэячсмитьбю")]
    [InlineData("~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>", "ЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ")]
    [InlineData("b", "и")]
    [InlineData("B", "И")]
    [InlineData("ghbdtn", "привет")]
    [InlineData("Ghbdtn", "Привет")]
    [InlineData("rfr ltkf", "как дела")]
    [InlineData(";`knsq", "жёлтый")]
    [InlineData("Bdfy", "Иван")]
    public void LayoutMapper_ConvertsAll66KeysEnToRu(string input, string expected)
    {
        Assert.Equal(expected, LayoutMapper.ConvertEnToRu(input));
    }

    [Theory]
    [InlineData("ёйцукенгшщзхъфывапролджэячсмитьбю", "`qwertyuiop[]asdfghjkl;'zxcvbnm,.")]
    [InlineData("ЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ", "~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>")]
    [InlineData("и", "b")]
    [InlineData("И", "B")]
    [InlineData("руддщ", "hello")]
    [InlineData("Руддщ", "Hello")]
    [InlineData("цщкдв", "world")]
    public void LayoutMapper_ConvertsAll66KeysRuToEn(string input, string expected)
    {
        Assert.Equal(expected, LayoutMapper.ConvertRuToEn(input));
    }

    [Theory]
    [InlineData("b", KeyboardLayout.English, KeyboardLayout.Russian, "и")]
    [InlineData("B", KeyboardLayout.English, KeyboardLayout.Russian, "И")]
    [InlineData("z", KeyboardLayout.English, KeyboardLayout.Russian, "я")]
    [InlineData("Z", KeyboardLayout.English, KeyboardLayout.Russian, "Я")]
    [InlineData("e", KeyboardLayout.English, KeyboardLayout.Russian, "у")]
    [InlineData("E", KeyboardLayout.English, KeyboardLayout.Russian, "У")]
    [InlineData("Bdfy", KeyboardLayout.English, KeyboardLayout.Russian, "Иван")]
    public void LanguageDetector_SwitchesSingleLetterAndCapitalI(
        string word, KeyboardLayout layout, KeyboardLayout expectedTarget, string expectedConverted)
    {
        var detector = new LanguageDetector(_dict);
        var result = detector.Analyze(word, layout, _settings);

        Assert.True(result.ShouldSwitch, $"Expected switch for '{word}' ({result.Reason})");
        Assert.Equal(expectedTarget, result.TargetLayout);
        Assert.Equal(expectedConverted, result.ConvertedWord);
    }

    [Fact]
    public void LanguageDetector_DoesNotSwitchEnglishAOrI_OrRussianSingleLetters()
    {
        var detector = new LanguageDetector(_dict);

        Assert.False(detector.Analyze("a", KeyboardLayout.English, _settings).ShouldSwitch);
        Assert.False(detector.Analyze("I", KeyboardLayout.English, _settings).ShouldSwitch);
        Assert.False(detector.Analyze("b", KeyboardLayout.English, _settings, trailingSeparator: ')').ShouldSwitch);

        foreach (var ruSingle in new[] { "а", "в", "и", "к", "о", "с", "у", "я", "И", "В" })
        {
            Assert.False(detector.Analyze(ruSingle, KeyboardLayout.Russian, _settings).ShouldSwitch);
        }
    }

    [Fact]
    public void SwitcherEngine_HandlesRussianSentenceWithSingleLetterI_InEnLayout()
    {
        var engine = new SwitcherEngine(_settings, _dict);

        var output = SimulateTyping(engine, "ghbdtn b gjrf ", KeyboardLayout.English);
        Assert.Equal("привет и пока ", output);
    }

    [Theory]
    [InlineData("ghbdtn", "привет")]
    [InlineData("cgfcb,j", "спасибо")]
    [InlineData("gjrf", "пока")]
    [InlineData("lj,hsq", "добрый")]
    [InlineData("ghjuhfvvf", "программа")]
    [InlineData("rkfdbfnehf", "клавиатура")]
    [InlineData("hfcrkflrf", "раскладка")]
    [InlineData("xtkjdtr", "человек")]
    [InlineData("gjxtvenj", "почемуто")]
    [InlineData("ghjcnj", "просто")]
    [InlineData("ctujlyz", "сегодня")]
    public void LanguageDetector_SwitchesEnToRu_RealRussianWords(string typedEn, string expectedRu)
    {
        var detector = new LanguageDetector(_dict);
        var result = detector.Analyze(typedEn, KeyboardLayout.English, _settings);

        Assert.True(result.ShouldSwitch, $"Expected '{typedEn}' -> '{expectedRu}' ({result.Reason})");
        Assert.Equal(KeyboardLayout.Russian, result.TargetLayout);
        Assert.Equal(expectedRu, result.ConvertedWord);
    }

    [Theory]
    [InlineData("ghbdtn ", "привет ")]
    [InlineData("rfr ltkf ", "как дела ")]
    [InlineData("dct [jhjij ", "все хорошо ")]
    [InlineData("z k.,k. rjat ", "я люблю кофе ")]
    [InlineData("ghjcnj ntcn ", "просто тест ")]
    [InlineData("yf xfcf[ ", "на часах ")]
    [InlineData("bp ljvf ", "из дома ")]
    [InlineData("yt pyf. ", "не знаю ")]
    [InlineData("lf yt vjukf ", "да не могла ")]
    public void SwitcherEngine_SwitchesFullRussianSentencesFromEnLayout(string typed, string expected)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var actual = SimulateTyping(engine, typed, KeyboardLayout.English);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("руддщ цщкдв ", "hello world ")]
    [InlineData("пщщв ьщктштп ", "good morning ")]
    [InlineData("ерфтлы ф дще ", "thanks a lot ")]
    [InlineData("здуфыу рудз ", "please help ")]
    [InlineData("цруку фку нщг ", "where are you ")]
    [InlineData("ершы шы еуые ", "this is test ")]
    public void SwitcherEngine_SwitchesEnglishSentencesFromRuLayout(string typed, string expected)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var actual = SimulateTyping(engine, typed, KeyboardLayout.Russian);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("hello world this is a test message for layout switcher ")]
    [InlineData("please check the settings window and save your configuration ")]
    [InlineData("async await public static readonly string class record interface ")]
    [InlineData("getUserId myVariable camelCase http://localhost:5000 user@example.com ")]
    public void SwitcherEngine_ZeroFalsePositives_OnValidEnglishText(string validEnglish)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var actual = SimulateTyping(engine, validEnglish, KeyboardLayout.English, autoSwitchSystemLayout: false);
        Assert.Equal(validEnglish, actual);
    }

    [Theory]
    [InlineData("привет мир это тестовое сообщение для проверки работы программы ")]
    [InlineData("сегодня отличный день и всё работает очень быстро и точно ")]
    [InlineData("пожалуйста проверь настройки и добавь слово в исключения ")]
    public void SwitcherEngine_ZeroFalsePositives_OnValidRussianText(string validRussian)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var actual = SimulateTyping(engine, validRussian, KeyboardLayout.Russian, autoSwitchSystemLayout: false);
        Assert.Equal(validRussian, actual);
    }

    [Theory]
    [InlineData("ghbdtn,", "привет,")]
    [InlineData("ghbdtn.", "привет.")]
    [InlineData("ghbdtn/", "привет.")]
    [InlineData("ghbdtn?", "привет,")]
    [InlineData("hello,", "hello,")]
    [InlineData("world.", "world.")]
    public void SwitcherEngine_HandlesTrailingPunctuationCorrectly(string typed, string expected)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var actual = SimulateTyping(engine, typed + " ", KeyboardLayout.English);
        Assert.Equal(expected + " ", actual);
    }

    [Theory]
    [InlineData("ПРивет", KeyboardLayout.Russian, "Привет")]
    [InlineData("HEllo", KeyboardLayout.English, "Hello")]
    [InlineData("привет1", KeyboardLayout.Russian, "привет!")]
    [InlineData("дела7", KeyboardLayout.Russian, "дела?")]
    [InlineData("сонатуБаха", KeyboardLayout.Russian, "сонату Баха")]
    [InlineData("9хорошо", KeyboardLayout.Russian, "(хорошо")]
    [InlineData("(хорошо0", KeyboardLayout.Russian, "(хорошо)")]
    [InlineData("пирогб", KeyboardLayout.Russian, "пирог,")]
    [InlineData("рубю", KeyboardLayout.Russian, "руб.")]
    [InlineData("хочуЁ", KeyboardLayout.Russian, "хочу!")]
    [InlineData("почемуто", KeyboardLayout.Russian, "почему-то")]
    [InlineData("чтото", KeyboardLayout.Russian, "что-то")]
    [InlineData("кембы", KeyboardLayout.Russian, "кем бы")]
    [InlineData("хорошобы", KeyboardLayout.Russian, "хорошо бы")]
    public void SmartTricks_FixesAll7Tricks(string input, KeyboardLayout layout, string expected)
    {
        var tricks = new SmartTricksEngine(_dict);
        var res = tricks.TryApply(input, layout, _settings);

        Assert.True(res.Applied, $"Expected trick for '{input}'");
        Assert.Equal(expected, res.Replacement);
    }

    [Theory]
    [InlineData("МТС", KeyboardLayout.Russian)]
    [InlineData("HTTP", KeyboardLayout.English)]
    [InlineData("гриб", KeyboardLayout.Russian)]
    [InlineData("знаю", KeyboardLayout.Russian)]
    [InlineData("люблю", KeyboardLayout.Russian)]
    [InlineData("поэтому", KeyboardLayout.Russian)]
    [InlineData("чтобы", KeyboardLayout.Russian)]
    [InlineData("v1", KeyboardLayout.English)]
    public void SmartTricks_DoesNotCorruptValidWordsOrAcronyms(string input, KeyboardLayout layout)
    {
        var tricks = new SmartTricksEngine(_dict);
        Assert.False(tricks.TryApply(input, layout, _settings).Applied);
    }

    [Theory]
    [InlineData("ежик", "ёжик")]
    [InlineData("Елка", "Ёлка")]
    [InlineData("ПРИДЕТ", "ПРИДЁТ")]
    [InlineData("еще", "ещё")]
    [InlineData("зеленый", "зелёный")]
    [InlineData("самолет", "самолёт")]
    public void YoFicator_FixesUnambiguousWordsAndPreservesCase(string input, string expected)
    {
        var yo = new YoFicator(_dict);
        Assert.True(yo.TryFix(input, out var actual));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void YoFicator_DoesNotTouchHomographs()
    {
        var yo = new YoFicator(_dict);
        Assert.False(yo.TryFix("все", out _));
        Assert.False(yo.TryFix("небо", out _));
        Assert.False(yo.TryFix("падеж", out _));
    }

    [Theory]
    [InlineData("teh", KeyboardLayout.English, "the")]
    [InlineData("Teh", KeyboardLayout.English, "The")]
    [InlineData("приевт", KeyboardLayout.Russian, "привет")]
    [InlineData("Приевт", KeyboardLayout.Russian, "Привет")]
    [InlineData("спсибо", KeyboardLayout.Russian, "спасибо")]
    public void TypoCorrector_FixesCommonTypos(string input, KeyboardLayout layout, string expected)
    {
        var corrector = new TypoCorrector(_dict);
        Assert.True(corrector.TryCorrect(input, layout, _settings, out var actual));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void PasswordRule_ProtectsInEn_AndAutoSwitchesFromRuToEn()
    {
        var detector = new LanguageDetector(_dict);

        // In EN: password protected, never switched
        Assert.False(detector.Analyze("P@ssw0rd123", KeyboardLayout.English, _settings).ShouldSwitch);

        // Same password typed accidentally in RU layout -> forced to EN!
        var ruTyped = LayoutMapper.ConvertEnToRu("P@ssw0rd123"); // З"ыыц0кв123
        var res = detector.Analyze(ruTyped, KeyboardLayout.Russian, _settings);
        Assert.True(res.ShouldSwitch);
        Assert.True(res.IsPasswordForce);
        Assert.Equal(KeyboardLayout.English, res.TargetLayout);
        Assert.Equal("P@ssw0rd123", res.ConvertedWord);
    }

    [Fact]
    public void SwitcherEngine_DoubleShiftUndo_LearnsException()
    {
        var engine = new SwitcherEngine(_settings, _dict);
        string? learnedWord = null;
        engine.OnWordLearned += w => learnedWord = w;

        // "zdfy " -> "яван " or custom non-protected slang like "rjkz " ("коля")
        EngineCommand? cmd = null;
        foreach (char c in "rjkz ")
            cmd = engine.OnCharacterTyped(c, KeyboardLayout.English, isExcludedContext: false);

        Assert.NotNull(cmd);
        Assert.Equal(SwitchActionType.AutoSwitch, cmd!.ActionType);
        Assert.Equal("коля ", cmd.ReplacementText);
        Assert.True(cmd.SuppressTriggerKey);
        Assert.Equal(4, cmd.BackspaceCount);

        var undoCmd = engine.OnManualConvertOrUndo(KeyboardLayout.Russian, preferUndo: true);
        Assert.NotNull(undoCmd);
        Assert.Equal(SwitchActionType.Undo, undoCmd!.ActionType);
        Assert.Equal("rjkz ", undoCmd.ReplacementText);
        Assert.Equal("rjkz", learnedWord);

        // Retyping "rjkz " must NOT auto-switch
        EngineCommand? secondCmd = null;
        foreach (char c in "rjkz ")
            secondCmd = engine.OnCharacterTyped(c, KeyboardLayout.English, isExcludedContext: false);
        Assert.Null(secondCmd);
    }

    [Fact]
    public void SwitcherEngine_BackspaceAndRetype_AutoLearnsWord()
    {
        var engine = new SwitcherEngine(_settings, _dict);
        string? learned = null;
        engine.OnWordLearned += w => learned = w;

        foreach (char c in "ntcn ")
            engine.OnCharacterTyped(c, KeyboardLayout.English, isExcludedContext: false);

        // Simulate user hitting Backspace 5 times (erasing "тест ") and retyping "ntcn "
        for (int i = 0; i < 5; i++)
            engine.OnBackspace();

        EngineCommand? retypeCmd = null;
        foreach (char c in "ntcn ")
            retypeCmd = engine.OnCharacterTyped(c, KeyboardLayout.English, isExcludedContext: false);

        Assert.Null(retypeCmd);
        Assert.Equal("ntcn", learned);
    }

    [Fact]
    public void SwitcherEngine_RespectsPause()
    {
        var engine = new SwitcherEngine(_settings, _dict);
        Assert.True(engine.TogglePause());

        EngineCommand? cmd = null;
        foreach (char c in "ghbdtn ")
            cmd = engine.OnCharacterTyped(c, KeyboardLayout.English, isExcludedContext: false);

        Assert.Null(cmd);
    }

    [Fact]
    public void SettingsStore_MigratesLegacyJsonToV4()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"smartswitcher_test_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tempFile, """{"MinAutoSwitchWordLength":2,"DarkMode":true,"AutoSwitchEnabled":true}""");
            var store = new SettingsStore(tempFile);
            var loaded = store.Load();

            Assert.Equal(4, loaded.SchemaVersion);
            Assert.Equal(1, loaded.MinAutoSwitchWordLength);
            Assert.True(loaded.SmartTricksEnabled);
            Assert.True(loaded.LiveMidWordSwitchEnabled);
            Assert.True(loaded.AutoSwitchPasswordsToEn);
            Assert.True(loaded.CaretBadgeEnabled);
            Assert.True(loaded.AutoFixCapsLockEnabled);
            Assert.True(loaded.SelectionCaseEnabled);
            Assert.Equal("marigold", loaded.PaletteId);
            Assert.Equal("Alt+Pause", loaded.SelectionCaseHotkey);

            // Also verify v3 -> v4 preserves user's palette while enabling mid-word switching
            File.WriteAllText(tempFile, """{"SchemaVersion":3,"PaletteId":"seaglass","DarkMode":false,"AutoSwitchEnabled":true}""");
            var upgraded = new SettingsStore(tempFile).Load();
            Assert.Equal(4, upgraded.SchemaVersion);
            Assert.Equal("seaglass", upgraded.PaletteId);
            Assert.False(upgraded.DarkMode);
            Assert.True(upgraded.LiveMidWordSwitchEnabled);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData("пРИВЕТ", true, "Привет")]
    [InlineData("hELLO", true, "Hello")]
    [InlineData("сПАСИБО!", true, "Спасибо!")]
    [InlineData("дОБРЫЙ", true, "Добрый")]
    public void CaseAndCapsEngine_FixesInvertedCapsLockWords(string input, bool capsOn, string expected)
    {
        Assert.True(CaseAndCapsEngine.TryFixInvertedCapsLock(input, capsOn, _settings, out var fixedWord));
        Assert.Equal(expected, fixedWord);
    }

    [Theory]
    [InlineData("API", true)]
    [InlineData("URL", true)]
    [InlineData("PDF", true)]
    [InlineData("ПРИВЕТ", true)]
    [InlineData("iPhone", true)]
    [InlineData("eBay", true)]
    [InlineData("camelCase", true)]
    [InlineData("dB", true)]
    [InlineData("пРИВЕТ", false)]
    public void CaseAndCapsEngine_AvoidsFalsePositivesOnAcronymsCamelCaseOrCapsOff(string input, bool capsOn)
    {
        Assert.False(CaseAndCapsEngine.TryFixInvertedCapsLock(input, capsOn, _settings, out _));
    }

    [Fact]
    public void SwitcherEngine_FixesChainedAutoSwitchAndCapsLock_AndRequestsCapsOff()
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var (text, finalLayout, capsStillOn, commands) = SimulateTypingDetailed(
            engine, "gHBDTN ", KeyboardLayout.English, initialCapsOn: true);

        Assert.Equal("Привет ", text);
        Assert.Equal(KeyboardLayout.Russian, finalLayout);
        Assert.False(capsStillOn);
        Assert.Contains(commands, c => c.ActionType == SwitchActionType.AutoSwitch && c.TurnOffCapsLock);
    }

    [Fact]
    public void SwitcherEngine_FixesDirectRussianCapsLock_AndRequestsCapsOff()
    {
        var engine = new SwitcherEngine(_settings, _dict);
        EngineCommand? cmd = null;
        foreach (char c in "пРИВЕТ ")
        {
            cmd = engine.OnCharacterTyped(c, KeyboardLayout.Russian, isExcludedContext: false, capsLockOn: true);
        }

        Assert.NotNull(cmd);
        Assert.Equal(SwitchActionType.CapsLockFix, cmd.ActionType);
        Assert.Equal("Привет ", cmd.ReplacementText);
        Assert.True(cmd.TurnOffCapsLock);
    }

    [Theory]
    [InlineData("привет мир. как дела?", "Привет мир. Как дела?")]
    [InlineData("Привет мир. Как дела?", "ПРИВЕТ МИР. КАК ДЕЛА?")]
    [InlineData("ПРИВЕТ МИР. КАК ДЕЛА?", "привет мир. как дела?")]
    [InlineData("hello world", "Hello world")]
    [InlineData("Hello world", "HELLO WORLD")]
    [InlineData("HELLO WORLD", "hello world")]
    public void CaseAndCapsEngine_CyclesThreeCaseStates(string input, string expected)
    {
        Assert.Equal(expected, CaseAndCapsEngine.CycleCase(input));
    }

    [Theory]
    [InlineData("ЫьфкеЫцшесрук", KeyboardLayout.Russian, "SmartSwitcher", KeyboardLayout.English)]
    [InlineData("ghbdtn", KeyboardLayout.English, "привет", KeyboardLayout.Russian)]
    [InlineData("руддщ", KeyboardLayout.Russian, "hello", KeyboardLayout.English)]
    [InlineData("цщкдв", KeyboardLayout.Russian, "world", KeyboardLayout.English)]
    [InlineData("cgfcb,j", KeyboardLayout.English, "спасибо", KeyboardLayout.Russian)]
    [InlineData("gj;fkeqcnf", KeyboardLayout.English, "пожалуйста", KeyboardLayout.Russian)]
    [InlineData("ьнЕуые", KeyboardLayout.Russian, "myTest", KeyboardLayout.English)]
    public void SwitcherEngine_SwitchesMidWordWithoutSpace(
        string typedWithoutSpace, KeyboardLayout startLayout, string expectedText, KeyboardLayout expectedLayout)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var (actual, finalLayout, _, commands) = SimulateTypingDetailed(engine, typedWithoutSpace, startLayout);

        Assert.Equal(expectedText, actual);
        Assert.Equal(expectedLayout, finalLayout);
        Assert.Contains(commands, c => c.ActionType == SwitchActionType.AutoSwitch && c.SuppressTriggerKey);
    }

    [Fact]
    public void SwitcherEngine_MidWordDoubleShiftUndo_RestoresPrefixAndLearnsException()
    {
        var engine = new SwitcherEngine(_settings, _dict);
        string? learned = null;
        engine.OnWordLearned += w => learned = w;

        EngineCommand? switchCmd = null;
        foreach (char c in "Ыьфке")
            switchCmd = engine.OnCharacterTyped(c, KeyboardLayout.Russian, isExcludedContext: false);

        Assert.NotNull(switchCmd);
        Assert.Equal("Smart", switchCmd!.ReplacementText);
        Assert.Equal(KeyboardLayout.English, switchCmd.ToLayout);

        var undoCmd = engine.OnManualConvertOrUndo(KeyboardLayout.English, preferUndo: true);
        Assert.NotNull(undoCmd);
        Assert.Equal(SwitchActionType.Undo, undoCmd!.ActionType);
        Assert.Equal("Ыьфке", undoCmd.ReplacementText);
        Assert.Equal(KeyboardLayout.Russian, undoCmd.ToLayout);
        Assert.Equal("Ыьфке", learned);
    }

    [Theory]
    [InlineData("SmartSwitcher", KeyboardLayout.English)]
    [InlineData("TypeScript", KeyboardLayout.English)]
    [InlineData("Kubernetes", KeyboardLayout.English)]
    [InlineData("blazor", KeyboardLayout.English)]
    [InlineData("mudblazor", KeyboardLayout.English)]
    [InlineData("https://github.com", KeyboardLayout.English)]
    [InlineData("user@gmail.com", KeyboardLayout.English)]
    [InlineData("P@ssw0rd123", KeyboardLayout.English)]
    [InlineData("рефакторинг", KeyboardLayout.Russian)]
    [InlineData("скриншот", KeyboardLayout.Russian)]
    [InlineData("Антигравити", KeyboardLayout.Russian)]
    public void SwitcherEngine_MidWord_ZeroFalsePositivesOnRightLayoutWords(string typedWithoutSpace, KeyboardLayout layout)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var (actual, finalLayout, _, commands) = SimulateTypingDetailed(engine, typedWithoutSpace, layout);

        Assert.Equal(typedWithoutSpace, actual);
        Assert.Equal(layout, finalLayout);
        Assert.Empty(commands);
    }

    [Fact]
    public void SmartConfigSerializer_RoundTripsAndRejectsInvalidJson()
    {
        var custom = _settings with
        {
            PaletteId = "seaglass",
            DarkMode = true,
            LiveMidWordSwitchEnabled = false,
            CaretBadgeEnabled = false,
            AutoFixCapsLockEnabled = true,
            SelectionCaseEnabled = true,
            SelectionCaseHotkey = "Ctrl+Shift+U",
            ExceptionWords = new List<string> { "docker", "webview2" },
            LearnedExceptionWords = new List<string> { "ghbdtn" },
            ExceptionApps = new List<string> { "code", "telegram" }
        };

        var json = SmartConfigSerializer.ExportJson(custom);
        Assert.Contains("\"app\": \"SmartSwitcher\"", json);
        Assert.Contains("\"seaglass\"", json);
        Assert.Contains("\"liveMidWordSwitch\"", json);

        Assert.True(SmartConfigSerializer.TryImportJson(json, new AppSettings(), out var imported, out var err));
        Assert.Null(err);
        Assert.Equal("seaglass", imported.PaletteId);
        Assert.True(imported.DarkMode);
        Assert.False(imported.LiveMidWordSwitchEnabled);
        Assert.False(imported.CaretBadgeEnabled);
        Assert.Equal("Ctrl+Shift+U", imported.SelectionCaseHotkey);
        Assert.Equal(new[] { "docker", "webview2" }, imported.ExceptionWords);
        Assert.Equal(new[] { "ghbdtn" }, imported.LearnedExceptionWords);
        Assert.Equal(new[] { "code", "telegram" }, imported.ExceptionApps);

        Assert.False(SmartConfigSerializer.TryImportJson("{invalid-json", _settings, out _, out var badErr));
        Assert.False(string.IsNullOrWhiteSpace(badErr));
    }

    [Fact]
    public void LanguageDetector_ProtectsSingleEWithListOrSymbolSeparators_AndEnglishUppercaseE()
    {
        var detector = new LanguageDetector(_dict);

        foreach (char sep in new[] { ')', '.', '-', '=', '/', '\\', ':' })
        {
            Assert.False(detector.Analyze("e", KeyboardLayout.English, _settings, trailingSeparator: sep).ShouldSwitch);
        }

        // In active English prose, uppercase 'E' stays English ("Vitamin E is good")
        Assert.False(detector.Analyze("E", KeyboardLayout.English, _settings, recentContextLayout: KeyboardLayout.English).ShouldSwitch);

        // User exception word still blocks single-letter switching
        var withException = new AppSettings
        {
            ExceptionWords = new List<string>(_settings.ExceptionWords) { "e" }
        };
        Assert.False(detector.Analyze("e", KeyboardLayout.English, withException).ShouldSwitch);
    }

    [Theory]
    [InlineData("e ", KeyboardLayout.English, "у ", KeyboardLayout.Russian)]
    [InlineData("SmartSwitcher e vtyz ", KeyboardLayout.English, "SmartSwitcher у меня ", KeyboardLayout.Russian)]
    [InlineData("SmartSwitcher. E vtyz ", KeyboardLayout.English, "SmartSwitcher. У меня ", KeyboardLayout.Russian)]
    [InlineData("d ljvt ", KeyboardLayout.English, "в доме ", KeyboardLayout.Russian)]
    [InlineData("c nj,jq ", KeyboardLayout.English, "с тобой ", KeyboardLayout.Russian)]
    [InlineData("r lheue ", KeyboardLayout.English, "к другу ", KeyboardLayout.Russian)]
    [InlineData("j nt,t ", KeyboardLayout.English, "о тебе ", KeyboardLayout.Russian)]
    [InlineData("f tckb ", KeyboardLayout.English, "а если ", KeyboardLayout.Russian)]
    [InlineData("d gjytltkmybr", KeyboardLayout.English, "в понедельник", KeyboardLayout.Russian)]
    [InlineData("привет ф пщщв ", KeyboardLayout.Russian, "привет a good ", KeyboardLayout.English)]
    [InlineData("d  ljvt ", KeyboardLayout.English, "d  доме ", KeyboardLayout.Russian)]
    public void SwitcherEngine_SingleEAndNeighborRetroactiveSwitching(
        string typed, KeyboardLayout startLayout, string expectedText, KeyboardLayout expectedLayout)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var res = SimulateTypingDetailed(engine, typed, startLayout);

        Assert.Equal(expectedText, res.Text);
        Assert.Equal(expectedLayout, res.FinalLayout);
    }

    [Theory]
    [InlineData("Vitamin E is good ")]
    [InlineData("Press F to pay respects ")]
    [InlineData("Vitamin C is great ")]
    [InlineData("Option D works ")]
    [InlineData("C is fast ")]
    public void SwitcherEngine_ZeroFalsePositives_OnEnglishSingleLettersAndAcronyms(string validEnglish)
    {
        var engine = new SwitcherEngine(_settings, _dict);
        var res = SimulateTypingDetailed(engine, validEnglish, KeyboardLayout.English);

        Assert.Equal(validEnglish, res.Text);
        Assert.Equal(KeyboardLayout.English, res.FinalLayout);
    }

    [Fact]
    public void SwitcherEngine_UndoAfterRetroactiveSinglePrefix_AndAfterSingleE()
    {
        // 1. Retroactive undo: "d ljvt " -> "в доме ", then Undo -> restores "d ljvt " cleanly
        var engineRetro = new SwitcherEngine(_settings, _dict);
        var retro = SimulateTypingDetailed(engineRetro, "d ljvt ", KeyboardLayout.English);
        Assert.Equal("в доме ", retro.Text);
        Assert.Equal(KeyboardLayout.Russian, retro.FinalLayout);

        var undoRetro = engineRetro.OnManualConvertOrUndo(KeyboardLayout.Russian, preferUndo: true);
        Assert.NotNull(undoRetro);
        Assert.Equal(SwitchActionType.Undo, undoRetro!.ActionType);
        Assert.Equal("в доме ".Length, undoRetro.BackspaceCount);
        Assert.Equal("d ljvt ", undoRetro.ReplacementText);
        Assert.Equal(KeyboardLayout.English, undoRetro.ToLayout);

        // 2. Single-letter Undo ("e " -> "у ") restores "e " WITHOUT permanently learning "e"
        var engineSingle = new SwitcherEngine(_settings, _dict);
        string? learned = null;
        engineSingle.OnWordLearned += w => learned = w;

        var single = SimulateTypingDetailed(engineSingle, "e ", KeyboardLayout.English);
        Assert.Equal("у ", single.Text);

        var undoSingle = engineSingle.OnManualConvertOrUndo(KeyboardLayout.Russian, preferUndo: true);
        Assert.NotNull(undoSingle);
        Assert.Equal("e ", undoSingle!.ReplacementText);
        Assert.Null(learned);

        // Next time user types "e " again in this session, it STILL switches to "у "
        var retype = SimulateTypingDetailed(engineSingle, "e ", KeyboardLayout.English);
        Assert.Equal("у ", retype.Text);
    }

    private static (string Text, KeyboardLayout FinalLayout, bool CapsOn, List<EngineCommand> Commands) SimulateTypingDetailed(
        SwitcherEngine engine,
        string input,
        KeyboardLayout startLayout,
        bool initialCapsOn = false)
    {
        var buffer = new List<char>();
        var commands = new List<EngineCommand>();
        var layout = startLayout;
        bool capsOn = initialCapsOn;

        foreach (char rawChar in input)
        {
            char physicalChar = rawChar;
            if (initialCapsOn && !capsOn && char.IsLetter(physicalChar))
            {
                // Hardware CapsLock is now OFF, so unshifted keys typed in input-Caps-ON become lowercase
                physicalChar = char.IsUpper(physicalChar) ? char.ToLowerInvariant(physicalChar) : char.ToUpperInvariant(physicalChar);
            }

            char typedChar = layout != startLayout
                ? LayoutMapper.Convert(physicalChar.ToString(), startLayout, layout)[0]
                : physicalChar;

            var cmd = engine.OnCharacterTyped(typedChar, layout, isExcludedContext: false, capsLockOn: capsOn);
            if (cmd is not null)
            {
                commands.Add(cmd);
                if (!cmd.SuppressTriggerKey)
                    buffer.Add(typedChar);

                int remove = Math.Min(cmd.BackspaceCount, buffer.Count);
                buffer.RemoveRange(buffer.Count - remove, remove);

                if (cmd.SwitchSystemLayout)
                    layout = cmd.ToLayout;

                if (cmd.TurnOffCapsLock)
                    capsOn = false;

                buffer.AddRange(cmd.ReplacementText);
            }
            else
            {
                buffer.Add(typedChar);
            }
        }

        return (new string(buffer.ToArray()), layout, capsOn, commands);
    }

    private static string SimulateTyping(
        SwitcherEngine engine,
        string input,
        KeyboardLayout startLayout,
        bool autoSwitchSystemLayout = true)
    {
        var buffer = new List<char>();
        var layout = startLayout;

        foreach (char rawChar in input)
        {
            char typedChar = rawChar;
            // If system layout flipped mid-sentence during test, translate subsequent keystrokes as physical keys would!
            if (autoSwitchSystemLayout && layout != startLayout)
            {
                typedChar = LayoutMapper.Convert(rawChar.ToString(), startLayout, layout)[0];
            }

            var cmd = engine.OnCharacterTyped(typedChar, layout, isExcludedContext: false);
            if (cmd is not null)
            {
                if (!cmd.SuppressTriggerKey)
                    buffer.Add(typedChar);

                int remove = Math.Min(cmd.BackspaceCount, buffer.Count);
                buffer.RemoveRange(buffer.Count - remove, remove);

                if (cmd.SwitchSystemLayout && autoSwitchSystemLayout)
                    layout = cmd.ToLayout;

                buffer.AddRange(cmd.ReplacementText);
            }
            else
            {
                buffer.Add(typedChar);
            }
        }

        return new string(buffer.ToArray());
    }
}
