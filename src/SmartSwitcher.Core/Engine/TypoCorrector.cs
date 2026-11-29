using System.Text;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Engine;

/// <summary>
/// Fixes common mechanical typos in Russian and English:
/// 1. Curated high-confidence typo dictionary (e.g. "teh" -> "the", "приевт" -> "привет").
/// 2. Single adjacent transposition (Damerau-Levenshtein distance 1) verified strictly against
///    the full 48k RU / 38k EN dictionaries when the original word is not a valid word.
/// </summary>
public sealed class TypoCorrector
{
    private readonly DictionaryProvider _dictionaries;

    private static readonly Dictionary<string, string> EnCommonTypos = new(StringComparer.Ordinal)
    {
        ["teh"] = "the",
        ["hte"] = "the",
        ["adn"] = "and",
        ["nad"] = "and",
        ["taht"] = "that",
        ["thta"] = "that",
        ["wiht"] = "with",
        ["wtih"] = "with",
        ["fomr"] = "from",
        ["thsi"] = "this",
        ["tihs"] = "this",
        ["waht"] = "what",
        ["whta"] = "what",
        ["hwat"] = "what",
        ["jsut"] = "just",
        ["jstu"] = "just",
        ["knwo"] = "know",
        ["konw"] = "know",
        ["ahve"] = "have",
        ["hvae"] = "have",
        ["becuase"] = "because",
        ["beacuse"] = "because",
        ["recieve"] = "receive",
        ["seperate"] = "separate",
        ["occured"] = "occurred",
        ["untill"] = "until",
        ["definately"] = "definitely",
        ["wierd"] = "weird",
        ["freind"] = "friend",
        ["peopel"] = "people",
        ["poeple"] = "people",
        ["thier"] = "their",
        ["helol"] = "hello",
        ["hlelo"] = "hello",
        ["wrold"] = "world",
        ["wolrd"] = "world",
        ["thnaks"] = "thanks",
        ["tahnsk"] = "thanks",
        ["plesae"] = "please",
        ["plase"] = "please"
    };

    private static readonly Dictionary<string, string> RuCommonTypos = new(StringComparer.Ordinal)
    {
        ["приевт"] = "привет",
        ["првиет"] = "привет",
        ["пирвет"] = "привет",
        ["привте"] = "привет",
        ["спсибо"] = "спасибо",
        ["спасиоб"] = "спасибо",
        ["спаисбо"] = "спасибо",
        ["пожалуста"] = "пожалуйста",
        ["пожалйуста"] = "пожалуйста",
        ["хооршо"] = "хорошо",
        ["хроошо"] = "хорошо",
        ["хоршоо"] = "хорошо",
        ["сегдоня"] = "сегодня",
        ["сегондя"] = "сегодня",
        ["завтар"] = "завтра",
        ["вчеар"] = "вчера",
        ["сейачс"] = "сейчас",
        ["сейчса"] = "сейчас",
        ["потмоу"] = "потому",
        ["поотму"] = "потому",
        ["просот"] = "просто",
        ["прсото"] = "просто",
        ["котрый"] = "который",
        ["коотрый"] = "который",
        ["котоырй"] = "который",
        ["можон"] = "можно",
        ["мжоно"] = "можно",
        ["нужон"] = "нужно",
        ["нжуно"] = "нужно",
        ["тольок"] = "только",
        ["тлоько"] = "только",
        ["очнеь"] = "очень",
        ["очнь"] = "очень",
        ["здеьс"] = "здесь",
        ["здсеь"] = "здесь",
        ["болшье"] = "больше",
        ["блоьше"] = "больше",
        ["меншье"] = "меньше",
        ["рабоат"] = "работа",
        ["раобта"] = "работа",
        ["прогармма"] = "программа",
        ["прогрмма"] = "программа",
        ["компьюетр"] = "компьютер",
        ["интерент"] = "интернет",
        ["телеофн"] = "телефон",
        ["сообщеине"] = "сообщение",
        ["вопорс"] = "вопрос",
        ["оветт"] = "ответ",
        ["вермя"] = "время",
        ["времня"] = "время",
        ["челвоек"] = "человек",
        ["человеек"] = "человек",
        ["конечон"] = "конечно",
        ["кноечно"] = "конечно"
    };

    public TypoCorrector(DictionaryProvider dictionaries)
    {
        _dictionaries = dictionaries;
    }

    public bool TryCorrect(string word, KeyboardLayout layout, AppSettings settings, out string corrected)
    {
        corrected = word;
        if (string.IsNullOrEmpty(word) || word.Length < 3 || word.Length > 24)
            return false;

        foreach (var ch in word)
        {
            if (!char.IsLetter(ch))
                return false;
        }

        foreach (var ex in settings.ExceptionWords)
        {
            if (string.Equals(ex, word, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        var lower = word.ToLowerInvariant();

        // Never alter valid words
        if (layout == KeyboardLayout.Russian && _dictionaries.IsRussianWord(lower))
            return false;
        if (layout == KeyboardLayout.English && _dictionaries.IsEnglishWord(lower))
            return false;

        if (layout == KeyboardLayout.Russian && RuCommonTypos.TryGetValue(lower, out var ruFixed) && ruFixed != lower)
        {
            corrected = PreserveCase(word, ruFixed);
            return true;
        }
        if (layout == KeyboardLayout.English && EnCommonTypos.TryGetValue(lower, out var enFixed) && enFixed != lower)
        {
            corrected = PreserveCase(word, enFixed);
            return true;
        }

        // Single adjacent transposition for words >= 4 chars (requires unique match in full dictionary)
        if (lower.Length >= 4)
        {
            var chars = lower.ToCharArray();
            string? uniqueCandidate = null;
            int matches = 0;

            for (int i = 0; i < chars.Length - 1; i++)
            {
                if (chars[i] == chars[i + 1]) continue;

                (chars[i], chars[i + 1]) = (chars[i + 1], chars[i]);
                var candidate = new string(chars);
                (chars[i], chars[i + 1]) = (chars[i + 1], chars[i]);

                bool isValid = layout == KeyboardLayout.Russian
                    ? _dictionaries.IsRussianWord(candidate)
                    : _dictionaries.IsEnglishWord(candidate);

                if (isValid)
                {
                    uniqueCandidate = candidate;
                    matches++;
                    if (matches > 1) break;
                }
            }

            if (matches == 1 && uniqueCandidate is not null)
            {
                corrected = PreserveCase(word, uniqueCandidate);
                return true;
            }
        }

        return false;
    }

    private static string PreserveCase(string original, string replacementLower)
    {
        if (original.All(char.IsUpper))
            return replacementLower.ToUpperInvariant();

        if (char.IsUpper(original[0]) && original.Skip(1).All(char.IsLower))
            return char.ToUpperInvariant(replacementLower[0]) + replacementLower[1..];

        var sb = new StringBuilder(replacementLower.Length);
        for (int i = 0; i < replacementLower.Length; i++)
        {
            bool upper = i < original.Length && char.IsUpper(original[i]);
            sb.Append(upper ? char.ToUpperInvariant(replacementLower[i]) : replacementLower[i]);
        }
        return sb.ToString();
    }
}
