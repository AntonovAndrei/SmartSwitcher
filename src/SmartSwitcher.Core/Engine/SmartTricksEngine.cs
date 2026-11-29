using System.Text;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Engine;

public sealed record TrickResult(
    bool Applied,
    string Replacement,
    string Description
);

/// <summary>
/// Implements all 7 signature "Smart Tricks" from SmartSwitcher:
/// 1. Double leading capitals ("ПРивет" -> "Привет", "HEllo" -> "Hello")
/// 2. Missed Shift for '!' or '?' ("привет1" -> "привет!", "дела7" -> "дела?")
/// 3. Split glued Russian words ("сонатуБаха" -> "сонату Баха")
/// 4. Missed Shift for parentheses ("9хорошо" -> "(хорошо", "(хорошо0" -> "(хорошо)")
/// 5. Wrong-layout period/comma on Russian words ("пирогб" -> "пирог,", "рубю" -> "руб.")
/// 6. Missed '!' hitting 'Ё' ("хочуЁ" -> "хочу!")
/// 7. Particles missing hyphen/space ("почемуто" -> "почему-то", "кембы" -> "кем бы")
/// </summary>
public sealed class SmartTricksEngine
{
    private static readonly Dictionary<string, string> ParticleRules = new(StringComparer.Ordinal)
    {
        ["почемуто"] = "почему-то",
        ["чтото"] = "что-то",
        ["ктото"] = "кто-то",
        ["гдето"] = "где-то",
        ["когдато"] = "когда-то",
        ["какойто"] = "какой-то",
        ["какаято"] = "какая-то",
        ["какоето"] = "какое-то",
        ["какието"] = "какие-то",
        ["както"] = "как-то",
        ["кудато"] = "куда-то",
        ["откудато"] = "откуда-то",
        ["зачемто"] = "зачем-то",
        ["чемто"] = "чем-то",
        ["комто"] = "ком-то",
        ["комуто"] = "кому-то",
        ["когото"] = "кого-то",
        ["чегото"] = "чего-то",
        ["чемуто"] = "чему-то",
        ["чейто"] = "чей-то",
        ["чьято"] = "чья-то",
        ["чьето"] = "чьё-то",
        ["чьёто"] = "чьё-то",
        ["почемулибо"] = "почему-либо",
        ["чтолибо"] = "что-либо",
        ["ктолибо"] = "кто-либо",
        ["гделибо"] = "где-либо",
        ["когдалибо"] = "когда-либо",
        ["каклибо"] = "как-либо",
        ["ктонибудь"] = "кто-нибудь",
        ["чтонибудь"] = "что-нибудь",
        ["гденибудь"] = "где-нибудь",
        ["когданибудь"] = "когда-нибудь",
        ["какнибудь"] = "как-нибудь",
        ["какойнибудь"] = "какой-нибудь",
        ["куданибудь"] = "куда-нибудь",
        ["кембы"] = "кем бы",
        ["хорошобы"] = "хорошо бы",
        ["еслибы"] = "если бы",
        ["можнобы"] = "можно бы",
        ["надобы"] = "надо бы",
        ["нужнобы"] = "нужно бы",
        ["былобы"] = "было бы",
        ["хотелосьбы"] = "хотелось бы",
        ["могбы"] = "мог бы",
        ["моглабы"] = "могла бы",
        ["чтоли"] = "что ли",
        ["врядли"] = "вряд ли",
        ["едвали"] = "едва ли",
        ["наврядли"] = "навряд ли",
        ["тожесамое"] = "то же самое",
        ["всетаки"] = "всё-таки",
        ["всётаки"] = "всё-таки",
        ["изза"] = "из-за",
        ["изпод"] = "из-под",
        ["помоему"] = "по-моему",
        ["потвоему"] = "по-твоему",
        ["посвоему"] = "по-своему",
        ["понашему"] = "по-нашему",
        ["повашему"] = "по-вашему"
    };

    private readonly DictionaryProvider _dictionaries;

    public SmartTricksEngine(DictionaryProvider dictionaries)
    {
        _dictionaries = dictionaries;
    }

    public TrickResult TryApply(string word, KeyboardLayout layout, AppSettings settings)
    {
        if (string.IsNullOrEmpty(word) || word.Length < 3)
            return NoTrick();

        // Respect user exceptions
        foreach (var ex in settings.ExceptionWords)
        {
            if (string.Equals(ex, word, StringComparison.OrdinalIgnoreCase))
                return NoTrick();
        }
        foreach (var ex in settings.LearnedExceptionWords)
        {
            if (string.Equals(ex, word, StringComparison.OrdinalIgnoreCase))
                return NoTrick();
        }

        // Trick 1: Double leading capitals ("ПРивет" -> "Привет", "HEllo" -> "Hello")
        if (TryFixDoubleCapital(word, out var dblCap))
            return new TrickResult(true, dblCap, "Двойная заглавная");

        // Trick 6: Missed '!' hitting 'Ё' ("хочуЁ" -> "хочу!")
        if (layout == KeyboardLayout.Russian && word.Length >= 3 && word[^1] == 'Ё' &&
            word[..^1].All(c => IsCyrillicLower(c)))
        {
            return new TrickResult(true, word[..^1] + "!", "Ё вместо !");
        }

        // Trick 2: Missed Shift for '!' or '?' ("привет1" -> "привет!", "дела7" -> "дела?")
        if (TryFixTrailingDigitPunctuation(word, layout, out var punctFixed))
            return new TrickResult(true, punctFixed, "Цифра вместо знака препинания");

        // Trick 4: Missed Shift for '(' or ')' ("9хорошо" -> "(хорошо", "(хорошо0" -> "(хорошо)")
        if (TryFixParentheses(word, out var parenFixed))
            return new TrickResult(true, parenFixed, "Цифра вместо скобки");

        // Trick 3: Split glued Russian words ("сонатуБаха" -> "сонату Баха")
        if (layout == KeyboardLayout.Russian && TrySplitGluedRussianWords(word, out var splitWords))
            return new TrickResult(true, splitWords, "Разрыв слипшихся слов");

        // Trick 5: Wrong-layout comma/period at end of Russian word ("пирогб" -> "пирог,", "рубю" -> "руб.")
        if (layout == KeyboardLayout.Russian && TryFixTrailingRuLayoutPunct(word, out var ruPunct))
            return new TrickResult(true, ruPunct, "Буква б/ю вместо запятой/точки");

        // Trick 7: Particles missing hyphen/space ("почемуто" -> "почему-то", "кембы" -> "кем бы")
        if (layout == KeyboardLayout.Russian && TryFixParticles(word, out var particleFixed))
            return new TrickResult(true, particleFixed, "Дефис/пробел в частицах");

        return NoTrick();
    }

    public static bool TryFixDoubleCapital(string word, out string result)
    {
        result = word;
        if (word.Length < 4) return false;

        // First two chars must be uppercase letters, remaining chars all lowercase letters (e.g., ПРивет, HEllo)
        if (!char.IsLetter(word[0]) || !char.IsLetter(word[1])) return false;
        if (!char.IsUpper(word[0]) || !char.IsUpper(word[1])) return false;

        for (int i = 2; i < word.Length; i++)
        {
            if (!char.IsLetter(word[i]) || !char.IsLower(word[i]))
                return false;
        }

        result = $"{word[0]}{char.ToLowerInvariant(word[1])}{word[2..]}";
        return true;
    }

    private bool TryFixTrailingDigitPunctuation(string word, KeyboardLayout layout, out string result)
    {
        result = word;
        if (word.Length < 3) return false;

        char last = word[^1];
        if (last != '1' && !(layout == KeyboardLayout.Russian && last == '7'))
            return false;

        var stem = word[..^1];
        // Stem must contain ONLY letters (prevents touching "v1", "test12", "1231")
        if (!stem.All(char.IsLetter))
            return false;

        // Avoid touching short technical codes like "x1" or "f1" -> stem >= 3 chars or known RU/EN word
        var lowerStem = stem.ToLowerInvariant();
        bool validWord = layout == KeyboardLayout.Russian
            ? _dictionaries.IsRussianWord(lowerStem)
            : _dictionaries.IsEnglishWord(lowerStem);

        if (stem.Length < 3 && !validWord)
            return false;

        // Only replace '1' -> '!' when it's a valid word or >= 3 Russian letters
        if (!validWord && !(layout == KeyboardLayout.Russian && stem.Length >= 3))
            return false;

        result = stem + (last == '1' ? '!' : '?');
        return true;
    }

    private bool TryFixParentheses(string word, out string result)
    {
        result = word;
        if (word.Length < 3) return false;

        // Leading '9' before letters: "9хорошо" -> "(хорошо"
        if (word[0] == '9')
        {
            var rest = word[1..];
            bool endsWithZero = rest.Length >= 3 && rest[^1] == '0';
            var core = endsWithZero ? rest[..^1] : rest;
            if (core.Length >= 2 && core.All(char.IsLetter))
            {
                result = endsWithZero ? $"({core})" : $"({core}";
                return true;
            }
        }

        // Trailing '0' after "(..." or letters: "(хорошо0" -> "(хорошо)", "хорошо0" -> "хорошо)"
        if (word[^1] == '0')
        {
            var body = word[..^1];
            if (body.StartsWith('('))
                body = body[1..];

            if (body.Length >= 3 && body.All(char.IsLetter))
            {
                result = word.StartsWith('(') ? $"({body})" : $"{body})";
                return true;
            }
        }

        return false;
    }

    private static bool TrySplitGluedRussianWords(string word, out string result)
    {
        result = word;
        if (word.Length < 5) return false;

        // All characters must be Cyrillic letters
        foreach (char c in word)
        {
            if (!IsCyrillicLetter(c))
                return false;
        }

        // Look for lowercase -> Uppercase transition after at least 2 chars, followed by >= 2 lowercase chars
        int splitIdx = -1;
        for (int i = 2; i <= word.Length - 3; i++)
        {
            if (IsCyrillicLower(word[i - 1]) && IsCyrillicUpper(word[i]) && IsCyrillicLower(word[i + 1]))
            {
                if (splitIdx != -1) return false; // More than one split -> ambiguous
                splitIdx = i;
            }
        }

        if (splitIdx <= 0) return false;

        result = $"{word[..splitIdx]} {word[splitIdx..]}";
        return true;
    }

    private bool TryFixTrailingRuLayoutPunct(string word, out string result)
    {
        result = word;
        if (word.Length < 3) return false;

        char last = word[^1];
        if (last is not ('б' or 'ю'))
            return false;

        var lower = word.ToLowerInvariant();
        if (_dictionaries.IsRussianWord(lower))
            return false; // Already a valid word (e.g. "гриб", "пою", "знаю", "люблю")

        var stem = word[..^1];
        var lowerStem = stem.ToLowerInvariant();

        if (!stem.All(IsCyrillicLetter))
            return false;

        // Require stem to be a verified Russian word in our 48k dictionary (or "руб")
        if (!_dictionaries.IsRussianWord(lowerStem) && lowerStem != "руб")
            return false;

        result = stem + (last == 'б' ? ',' : '.');
        return true;
    }

    private static bool TryFixParticles(string word, out string result)
    {
        result = word;
        var lower = word.ToLowerInvariant();
        if (!ParticleRules.TryGetValue(lower, out var target))
            return false;

        if (word.All(char.IsUpper))
        {
            result = target.ToUpperInvariant();
            return true;
        }

        if (char.IsUpper(word[0]))
        {
            result = char.ToUpperInvariant(target[0]) + target[1..];
            return true;
        }

        result = target;
        return true;
    }

    private static bool IsCyrillicLetter(char c) => IsCyrillicLower(c) || IsCyrillicUpper(c);
    private static bool IsCyrillicLower(char c) => (c >= 'а' && c <= 'я') || c == 'ё';
    private static bool IsCyrillicUpper(char c) => (c >= 'А' && c <= 'Я') || c == 'Ё';

    private static TrickResult NoTrick() => new(false, string.Empty, string.Empty);
}
