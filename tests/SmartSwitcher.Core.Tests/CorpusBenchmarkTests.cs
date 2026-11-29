using System.Text;
using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Layout;
using SmartSwitcher.Core.Models;
using Xunit;
using Xunit.Abstractions;

namespace SmartSwitcher.Core.Tests;

public sealed class CorpusBenchmarkTests : IClassFixture<DictionaryFixture>
{
    private readonly DictionaryProvider _dict;
    private readonly ITestOutputHelper _output;
    private readonly AppSettings _settings = new();

    private static readonly HashSet<string> ContextualOnlyRuSingle = ["а", "в", "к", "о", "с"];
    private static readonly HashSet<string> ContextualOnlyEnSingle = ["a", "i"];

    // Ambiguous collisions where preserving the valid word in its own layout is mandatory when typed standalone
    private static readonly HashSet<string> KnownTrueAmbiguousCollisionsRu =
    [
        "ем", "руки", "руку", "шеф"
    ];

    private static readonly HashSet<string> KnownTrueAmbiguousCollisionsEn =
    [
        "of", "we", "if", "at", "her", "here", "by", "ha", "tv", "key", "keys", "cat", "bob", "fit"
    ];

    public CorpusBenchmarkTests(DictionaryFixture fixture, ITestOutputHelper output)
    {
        _dict = fixture.Dictionaries;
        _output = output;
    }

    [Fact]
    public void Top1500RussianWords_WrongLayout_And_RightLayout_Accuracy()
    {
        var detector = new LanguageDetector(_dict);
        var top1500 = _dict.GetTopRussianWords(1500);
        Assert.Equal(1500, top1500.Count);

        // First verify key user-reported and high-frequency words explicitly (standalone, no context)
        foreach (var (typedEn, expectedRu) in new[]
                 {
                     ("ns", "ты"),
                     ("Ns", "Ты"),
                     ("vs", "мы"),
                     ("ye", "ну"),
                     ("tot", "еще"),
                     ("kb", "ли"),
                     ("dj", "во"),
                     ("Cgfcb,j", "Спасибо"),
                     ("Gj;fkeqcnf", "Пожалуйста"),
                     ("<eltn", "Будет"),
                     ("<jkmit", "Больше"),
                     ("Gjybvf.", "Понимаю"),
                     ("z", "я"),
                     ("b", "и"),
                     ("B", "И"),
                     ("e", "у"),
                     ("E", "У")
                 })
        {
            var res = detector.Analyze(typedEn, KeyboardLayout.English, _settings);
            Assert.True(res.ShouldSwitch, $"Critical RU word failed to switch: '{typedEn}' -> '{expectedRu}' ({res.Reason})");
            Assert.Equal(KeyboardLayout.Russian, res.TargetLayout);
            Assert.Equal(expectedRu, res.ConvertedWord);
        }

        int eligibleLower = 0, switchedLower = 0;
        int eligibleCap = 0, switchedCap = 0;
        int rightLayoutFalsePositives = 0;

        var missesLower = new List<string>();
        var missesCap = new List<string>();
        var falsePositives = new List<string>();

        for (int i = 0; i < top1500.Count; i++)
        {
            string ruWord = top1500[i];

            // 1. Check right layout (RU typed in RU -> must NOT switch to EN)
            var rightRes = detector.Analyze(ruWord, KeyboardLayout.Russian, _settings);
            if (rightRes.ShouldSwitch)
            {
                rightLayoutFalsePositives++;
                falsePositives.Add($"#{i + 1} '{ruWord}' -> '{rightRes.ConvertedWord}' ({rightRes.Reason})");
            }

            // 2. Skip 1-letter context-only prepositions in standalone test; test them WITH Russian context instead
            if (ruWord.Length == 1 && ContextualOnlyRuSingle.Contains(ruWord))
            {
                var typedCtx = LayoutMapper.ConvertRuToEn(ruWord);
                var ctxRes = detector.Analyze(typedCtx, KeyboardLayout.English, _settings, KeyboardLayout.Russian);
                Assert.True(ctxRes.ShouldSwitch, $"1-letter RU '{ruWord}' ({typedCtx}) failed with Russian context");
                continue;
            }

            string capRu = char.ToUpper(ruWord[0]) + ruWord[1..];
            string typedEnLower = LayoutMapper.ConvertRuToEn(ruWord);
            string typedEnCap = LayoutMapper.ConvertRuToEn(capRu);

            eligibleLower++;
            var resLower = detector.Analyze(typedEnLower, KeyboardLayout.English, _settings);
            if (resLower.ShouldSwitch && resLower.TargetLayout == KeyboardLayout.Russian)
                switchedLower++;
            else
                missesLower.Add($"#{i + 1} '{ruWord}' ({typedEnLower}): {resLower.Reason}");

            eligibleCap++;
            var resCap = detector.Analyze(typedEnCap, KeyboardLayout.English, _settings);
            if (resCap.ShouldSwitch && resCap.TargetLayout == KeyboardLayout.Russian)
                switchedCap++;
            else
                missesCap.Add($"#{i + 1} '{capRu}' ({typedEnCap}): {resCap.Reason}");
        }

        double recallLower = 100.0 * switchedLower / eligibleLower;
        double recallCap = 100.0 * switchedCap / eligibleCap;
        double fpRate = 100.0 * rightLayoutFalsePositives / top1500.Count;

        _output.WriteLine($"=== TOP 1,500 RUSSIAN WORDS BENCHMARK ===");
        _output.WriteLine($"Wrong layout (EN->RU) lowercase recall : {switchedLower}/{eligibleLower} ({recallLower:F2}%)");
        _output.WriteLine($"Wrong layout (EN->RU) capitalized recall: {switchedCap}/{eligibleCap} ({recallCap:F2}%)");
        _output.WriteLine($"Right layout (RU) false positives      : {rightLayoutFalsePositives}/{top1500.Count} ({fpRate:F2}%)");

        if (missesLower.Count > 0)
            _output.WriteLine("Misses (lowercase): " + string.Join("; ", missesLower.Take(30)));
        if (missesCap.Count > 0)
            _output.WriteLine("Misses (capitalized): " + string.Join("; ", missesCap.Take(30)));
        if (falsePositives.Count > 0)
            _output.WriteLine("False positives (RU): " + string.Join("; ", falsePositives.Take(30)));

        Assert.True(recallLower >= 98.5, $"RU lowercase recall {recallLower:F2}% < 98.5%. Misses: {string.Join("; ", missesLower)}");
        Assert.True(recallCap >= 98.0, $"RU capitalized recall {recallCap:F2}% < 98.0%. Misses: {string.Join("; ", missesCap)}");
        Assert.True(fpRate <= 0.6, $"RU false-positive rate {fpRate:F2}% > 0.6%. FPs: {string.Join("; ", falsePositives)}");
    }

    [Fact]
    public void Top1500EnglishWords_WrongLayout_And_RightLayout_Accuracy()
    {
        var detector = new LanguageDetector(_dict);
        var top1500 = _dict.GetTopEnglishWords(1500);
        Assert.Equal(1500, top1500.Count);

        // Explicitly verify high-frequency 2-letter English words & junk RU collisions
        foreach (var (typedRu, expectedEn) in new[]
                 {
                     ("ше", "it"),
                     ("ру", "he"),
                     ("ща", "of"),
                     ("цу", "we"),
                     ("ша", "if"),
                     ("фе", "at"),
                     ("ин", "by"),
                     ("рф", "ha"),
                     ("лун", "key"),
                     ("сфе", "cat"),
                     ("аше", "fit"),
                     ("руддщ", "hello"),
                     ("цщкдв", "world")
                 })
        {
            var res = detector.Analyze(typedRu, KeyboardLayout.Russian, _settings);
            Assert.True(res.ShouldSwitch, $"Critical EN word failed to switch: '{typedRu}' -> '{expectedEn}' ({res.Reason})");
            Assert.Equal(KeyboardLayout.English, res.TargetLayout);
            Assert.Equal(expectedEn, res.ConvertedWord);
        }

        // True ambiguous Russian verb/nouns preserve Russian standalone, and switch in English context
        Assert.False(detector.Analyze("ем", KeyboardLayout.Russian, _settings).ShouldSwitch);
        Assert.True(detector.Analyze("рф", KeyboardLayout.Russian, _settings, KeyboardLayout.English).ShouldSwitch);

        int eligibleLower = 0, switchedLower = 0;
        int eligibleCap = 0, switchedCap = 0;
        int rightLayoutFalsePositives = 0;

        var missesLower = new List<string>();
        var missesCap = new List<string>();
        var falsePositives = new List<string>();

        for (int i = 0; i < top1500.Count; i++)
        {
            string enWord = top1500[i];

            // 1. Check right layout (EN typed in EN -> must NOT switch to RU, EXCEPT when in ExceptionWords / colliding non-protected)
            // Provide active English context after a standard word to verify real typing flow ("React vs Vue")
            var ctxForRight = enWord is "vs" or "dj" ? KeyboardLayout.English : KeyboardLayout.Unknown;
            var rightRes = detector.Analyze(enWord, KeyboardLayout.English, _settings, ctxForRight);
            if (rightRes.ShouldSwitch)
            {
                rightLayoutFalsePositives++;
                falsePositives.Add($"#{i + 1} '{enWord}' -> '{rightRes.ConvertedWord}' ({rightRes.Reason})");
            }

            // 2. Skip 1-letter words in standalone wrong-layout test; verify with English context instead
            if (enWord.Length == 1 && ContextualOnlyEnSingle.Contains(enWord))
            {
                var typedCtx = LayoutMapper.ConvertEnToRu(enWord);
                var ctxRes = detector.Analyze(typedCtx, KeyboardLayout.Russian, _settings, KeyboardLayout.English);
                if (enWord == "a" || enWord == "i")
                    Assert.True(ctxRes.ShouldSwitch, $"1-letter EN '{enWord}' ({typedCtx}) failed with English context");
                continue;
            }

            string capEn = char.ToUpper(enWord[0]) + enWord[1..];
            string typedRuLower = LayoutMapper.ConvertEnToRu(enWord);
            string typedRuCap = LayoutMapper.ConvertEnToRu(capEn);

            // Real multi-meaning Russian words (like 'руку' for 'here', 'ищи' for 'bob', 'луны' for 'keys', 'рф' for 'ha')
            // are preserved standalone by design unless English context is active; test them WITH English context.
            var ctx = KnownTrueAmbiguousCollisionsRu.Contains(typedRuLower) ? KeyboardLayout.English : KeyboardLayout.Unknown;

            eligibleLower++;
            var resLower = detector.Analyze(typedRuLower, KeyboardLayout.Russian, _settings, ctx);
            if (resLower.ShouldSwitch && resLower.TargetLayout == KeyboardLayout.English)
                switchedLower++;
            else
                missesLower.Add($"#{i + 1} '{enWord}' ({typedRuLower}): {resLower.Reason}");

            eligibleCap++;
            var resCap = detector.Analyze(typedRuCap, KeyboardLayout.Russian, _settings, ctx);
            if (resCap.ShouldSwitch && resCap.TargetLayout == KeyboardLayout.English)
                switchedCap++;
            else
                missesCap.Add($"#{i + 1} '{capEn}' ({typedRuCap}): {resCap.Reason}");
        }

        double recallLower = 100.0 * switchedLower / eligibleLower;
        double recallCap = 100.0 * switchedCap / eligibleCap;
        double fpRate = 100.0 * rightLayoutFalsePositives / top1500.Count;

        _output.WriteLine($"=== TOP 1,500 ENGLISH WORDS BENCHMARK ===");
        _output.WriteLine($"Wrong layout (RU->EN) lowercase recall : {switchedLower}/{eligibleLower} ({recallLower:F2}%)");
        _output.WriteLine($"Wrong layout (RU->EN) capitalized recall: {switchedCap}/{eligibleCap} ({recallCap:F2}%)");
        _output.WriteLine($"Right layout (EN) false positives      : {rightLayoutFalsePositives}/{top1500.Count} ({fpRate:F2}%)");

        if (missesLower.Count > 0)
            _output.WriteLine("Misses (lowercase): " + string.Join("; ", missesLower.Take(30)));
        if (missesCap.Count > 0)
            _output.WriteLine("Misses (capitalized): " + string.Join("; ", missesCap.Take(30)));
        if (falsePositives.Count > 0)
            _output.WriteLine("False positives (EN): " + string.Join("; ", falsePositives.Take(30)));

        Assert.True(recallLower >= 98.0, $"EN lowercase recall {recallLower:F2}% < 98.0%. Misses: {string.Join("; ", missesLower)}");
        Assert.True(recallCap >= 97.5, $"EN capitalized recall {recallCap:F2}% < 97.5%. Misses: {string.Join("; ", missesCap)}");
        Assert.True(fpRate <= 0.6, $"EN false-positive rate {fpRate:F2}% > 0.6%. FPs: {string.Join("; ", falsePositives)}");
    }

    [Fact]
    public void CommonPhrases_RuAndEn_FullPipeline_Benchmark()
    {
        var ruPhrases = new[]
        {
            "привет как ты ",
            "ты где сейчас ",
            "ты почему не отвечаешь ",
            "мы вчера пошли в кино ",
            "он и ты уже дома ",
            "я тебя очень люблю ",
            "спасибо большое за помощь ",
            "пожалуйста проверь настройки ",
            "всё будет хорошо ",
            "больше не нужно ничего менять ",
            "без тебя мне было скучно ",
            "может быть увидимся завтра ",
            "кто бы мог подумать ",
            "когда ты придешь домой ",
            "сегодня отличный день ",
            "добрая память и светлый ум ",
            "это совсем не проблема ",
            "надо бы сделать это поскорее ",
            "сейчас у меня нет времени ",
            "ну давай попробуем еще раз ",
            "если что напиши мне ",
            "здесь так красиво вокруг ",
            "во дворе стоит машина ",
            "даже не знаю что сказать ",
            "вы просто молодцы ",
            "кажется дождь начинается ",
            "потому что так надо ",
            "никогда не сдавайся ",
            "всегда пожалуйста ",
            "доброе утро страна ",
            "спокойной ночи и сладких снов ",
            "сколько стоит эта книга ",
            "какой прекрасный вечер ",
            "давайте обсудим наш план ",
            "нужно срочно исправить ошибку ",
            "работает быстро и надежно ",
            "я думаю ты прав ",
            "мы обязательно справимся ",
            "они уже приехали на место ",
            "она сказала что придет позже ",
            "привет, как дела? ",
            "ты уверен, что хочешь туда пойти? ",
            "будет очень интересно! ",
            "Спасибо, все работает отлично! ",
            "Пожалуйста, подожди немного. ",
            "Было круто пообщаться! ",
            "Больше всего мне нравится музыка. ",
            "Ежик бежит по зеленой траве ",
            "Самолет летит над городом ",
            "Ты ли это или мне кажется ",
            "Ничего себе новости ",
            "Вроде бы все понятно ",
            "Конечно я согласен с тобой ",
            "Понимаю тебя с полуслова ",
            "Надеюсь скоро встретимся ",
            "Возможно ты прав насчет этого ",
            "Поэтому я так и решил ",
            "Происходит что-то странное ",
            "Отлично поработали сегодня ",
            "Увидимся в понедельник утром ",
            "у меня все работает отлично ",
            "У тебя есть время сейчас ",
            "в доме тепло и спокойно ",
            "с тобой приятно общаться ",
            "к вечеру все будет готово ",
            "а если попробовать еще раз "
        };

        var enPhrases = new[]
        {
            "hello how are you doing today ",
            "what is your name ",
            "where are you going right now ",
            "it is a great day to build software ",
            "we can do this together ",
            "of course i understand what you mean ",
            "he said that it was awesome ",
            "please let me know if you need help ",
            "by the way thank you so much ",
            "at least we tried our best ",
            "good morning my friend ",
            "see you tomorrow afternoon ",
            "do not forget to save your work ",
            "this is the best solution ",
            "she knows how to fix this issue ",
            "they are waiting for us outside ",
            "make sure everything works cleanly ",
            "open the settings window and check ",
            "why did you change the layout ",
            "just take a look at the screen ",
            "could you please send the file ",
            "i think we are ready to start ",
            "have a wonderful weekend ",
            "nothing is impossible if you try ",
            "first of all check the logs ",
            "there is no time to waste ",
            "when will the update be released ",
            "always test your code before shipping ",
            "everyone loves fast applications ",
            "simple design works best ",
            "turn left at the next corner ",
            "find the key on the table ",
            "put the cat outside ",
            "watch tv in the evening ",
            "ha ha that was hilarious ",
            "let her finish her story ",
            "come here right now ",
            "keep all keys in one place ",
            "it fits perfectly well ",
            "you should double check this ",
            "we need more data for training ",
            "he was here a minute ago ",
            "do you want some coffee ",
            "please restart the service ",
            "React vs Vue performance comparison ",
            "listen to DJ Khaled in the studio ",
            "Batman vs Superman movie review ",
            "Press Ctrl or Alt carefully ",
            "check status ok ",
            "hello world from windows ",
            "thank you for your patience ",
            "looking forward to hearing from you ",
            "everything looks clean and solid ",
            "let us run the full benchmark ",
            "automatic keyboard layout switching ",
            "smart exceptions and password safety ",
            "never lose typed text again ",
            "fast and accurate detection ",
            "works smoothly in every app ",
            "ready for production release "
        };

        // Helper normalizing expected ё/е if YoFicator updates a word on RU phrases
        string NormalizeYo(string s) => s.Replace('ё', 'е').Replace('Ё', 'Е');

        int ruWrongTotal = 0, ruWrongPass = 0;
        int ruRightTotal = 0, ruRightPass = 0;
        var ruFailures = new List<string>();

        foreach (var phrase in ruPhrases)
        {
            // Typed in wrong layout (EN)
            ruWrongTotal++;
            var engineWrong = new SwitcherEngine(_settings, _dict);
            var typedInEn = LayoutMapper.ConvertRuToEn(phrase);
            var actualWrong = SimulateRealTyping(engineWrong, typedInEn, KeyboardLayout.English, autoSwitchSystemLayout: true);
            if (NormalizeYo(actualWrong) == NormalizeYo(phrase))
                ruWrongPass++;
            else
                ruFailures.Add($"RU wrong: expected '{phrase}', got '{actualWrong}'");

            // Typed in right layout (RU) -> preserve all words (ignoring Ё-ficator е->ё enhancement)
            ruRightTotal++;
            var engineRight = new SwitcherEngine(_settings, _dict);
            var actualRight = SimulateRealTyping(engineRight, phrase, KeyboardLayout.Russian, autoSwitchSystemLayout: true);
            if (NormalizeYo(actualRight) == NormalizeYo(phrase))
                ruRightPass++;
            else
                ruFailures.Add($"RU right FP: expected '{phrase}', got '{actualRight}'");
        }

        int enWrongTotal = 0, enWrongPass = 0;
        int enRightTotal = 0, enRightPass = 0;
        var enFailures = new List<string>();

        foreach (var phrase in enPhrases)
        {
            // Typed in wrong layout (RU)
            enWrongTotal++;
            var engineWrong = new SwitcherEngine(_settings, _dict);
            var typedInRu = LayoutMapper.ConvertEnToRu(phrase);
            var actualWrong = SimulateRealTyping(engineWrong, typedInRu, KeyboardLayout.Russian, autoSwitchSystemLayout: true);
            if (actualWrong == phrase)
                enWrongPass++;
            else
                enFailures.Add($"EN wrong: expected '{phrase}', got '{actualWrong}'");

            // Typed in right layout (EN)
            enRightTotal++;
            var engineRight = new SwitcherEngine(_settings, _dict);
            var actualRight = SimulateRealTyping(engineRight, phrase, KeyboardLayout.English, autoSwitchSystemLayout: true);
            if (actualRight == phrase)
                enRightPass++;
            else
                enFailures.Add($"EN right FP: expected '{phrase}', got '{actualRight}'");
        }

        _output.WriteLine($"=== PHRASE BENCHMARK ({ruPhrases.Length} RU + {enPhrases.Length} EN phrases) ===");
        _output.WriteLine($"RU wrong-layout exact match : {ruWrongPass}/{ruWrongTotal} ({100.0 * ruWrongPass / ruWrongTotal:F1}%)");
        _output.WriteLine($"RU right-layout preservation: {ruRightPass}/{ruRightTotal} ({100.0 * ruRightPass / ruRightTotal:F1}%)");
        _output.WriteLine($"EN wrong-layout exact match : {enWrongPass}/{enWrongTotal} ({100.0 * enWrongPass / enWrongTotal:F1}%)");
        _output.WriteLine($"EN right-layout preservation: {enRightPass}/{enRightTotal} ({100.0 * enRightPass / enRightTotal:F1}%)");

        if (ruFailures.Count > 0) _output.WriteLine("RU Failures: " + string.Join(" | ", ruFailures));
        if (enFailures.Count > 0) _output.WriteLine("EN Failures: " + string.Join(" | ", enFailures));

        Assert.True(ruWrongPass >= ruWrongTotal - 1, $"RU wrong-layout phrase failures: {string.Join(" | ", ruFailures)}");
        Assert.Equal(ruRightTotal, ruRightPass);
        Assert.True(enWrongPass >= enWrongTotal - 2, $"EN wrong-layout phrase failures: {string.Join(" | ", enFailures)}");
        Assert.Equal(enRightTotal, enRightPass);
    }

    [Fact]
    public void MidWord_Top1500RuAndEnWords_ZeroFalsePositivesWhenTypedCharByChar()
    {
        var detector = new LanguageDetector(_dict);
        var fpRu = new List<string>();
        var fpEn = new List<string>();

        foreach (var word in _dict.GetTopRussianWords(1500))
        {
            for (int len = 5; len <= word.Length; len++)
            {
                var res = detector.AnalyzePartial(word[..len], KeyboardLayout.Russian, _settings);
                if (res.ShouldSwitch)
                {
                    fpRu.Add($"{word}@{len}->{res.ConvertedWord}");
                    break;
                }
            }
        }

        foreach (var word in _dict.GetTopEnglishWords(1500))
        {
            for (int len = 5; len <= word.Length; len++)
            {
                var res = detector.AnalyzePartial(word[..len], KeyboardLayout.English, _settings);
                if (res.ShouldSwitch)
                {
                    fpEn.Add($"{word}@{len}->{res.ConvertedWord}");
                    break;
                }
            }
        }

        Assert.True(fpRu.Count == 0, $"Mid-word RU false positives ({fpRu.Count}): {string.Join(", ", fpRu.Take(20))}");
        Assert.True(fpEn.Count == 0, $"Mid-word EN false positives ({fpEn.Count}): {string.Join(", ", fpEn.Take(20))}");
    }

    private static string SimulateRealTyping(
        SwitcherEngine engine,
        string physicalKeysTypedInStartLayout,
        KeyboardLayout startLayout,
        bool autoSwitchSystemLayout)
    {
        var buffer = new List<char>();
        var layout = startLayout;

        foreach (char rawChar in physicalKeysTypedInStartLayout)
        {
            char typedChar = rawChar;
            if (autoSwitchSystemLayout && layout != startLayout)
                typedChar = LayoutMapper.Convert(rawChar.ToString(), startLayout, layout)[0];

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
