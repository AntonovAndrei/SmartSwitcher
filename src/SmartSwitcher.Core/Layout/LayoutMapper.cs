using System.Text;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Layout;

public static class LayoutMapper
{
    private const string EnChars = "`qwertyuiop[]asdfghjkl;'zxcvbnm,.~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>";
    private const string RuChars = "ёйцукенгшщзхъфывапролджэячсмитьбюЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ";

    private static readonly Dictionary<char, char> EnToRuMap = new();
    private static readonly Dictionary<char, char> RuToEnMap = new();

    static LayoutMapper()
    {
        for (int i = 0; i < EnChars.Length; i++)
        {
            EnToRuMap[EnChars[i]] = RuChars[i];
            RuToEnMap[RuChars[i]] = EnChars[i];
        }

        // Additional QWERTY <-> ЙЦУКЕН punctuation & digit-row Shift symbols
        EnToRuMap['/'] = '.';
        EnToRuMap['?'] = ',';
        EnToRuMap['@'] = '"';
        EnToRuMap['#'] = '№';
        EnToRuMap['$'] = ';';
        EnToRuMap['^'] = ':';
        EnToRuMap['&'] = '?';

        RuToEnMap['№'] = '#';
        RuToEnMap['?'] = '&';
        RuToEnMap[':'] = '^';
        RuToEnMap[';'] = '$';
        RuToEnMap['"'] = '@';
    }

    public static string ConvertEnToRu(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            sb.Append(EnToRuMap.TryGetValue(ch, out var mapped) ? mapped : ch);
        }
        return sb.ToString();
    }

    public static string ConvertRuToEn(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            sb.Append(RuToEnMap.TryGetValue(ch, out var mapped) ? mapped : ch);
        }
        return sb.ToString();
    }

    public static string Convert(string text, KeyboardLayout fromLayout, KeyboardLayout toLayout)
    {
        if (fromLayout == toLayout || string.IsNullOrEmpty(text))
            return text;

        return (fromLayout, toLayout) switch
        {
            (KeyboardLayout.English, KeyboardLayout.Russian) => ConvertEnToRu(text),
            (KeyboardLayout.Russian, KeyboardLayout.English) => ConvertRuToEn(text),
            _ => text
        };
    }

    /// <summary>
    /// Converts trailing separator typed at the end of a switched word.
    /// E.g., typing '/' in EN layout when intending '.' in RU layout ('ghbdtn/' -> 'привет.').
    /// </summary>
    public static char ConvertTrailingSeparator(char ch, KeyboardLayout fromLayout, KeyboardLayout toLayout)
    {
        if (fromLayout == KeyboardLayout.English && toLayout == KeyboardLayout.Russian)
        {
            return ch switch
            {
                '/' => '.',
                '?' => ',',
                '&' => '?',
                '^' => ':',
                '$' => ';',
                _ => ch
            };
        }

        if (fromLayout == KeyboardLayout.Russian && toLayout == KeyboardLayout.English)
        {
            return ch switch
            {
                '№' => '#',
                _ => ch
            };
        }

        return ch;
    }

    /// <summary>
    /// Automatically detects whether a selected text snippet is mostly Latin or Cyrillic
    /// and converts it to the opposite layout.
    /// </summary>
    public static (string Converted, KeyboardLayout From, KeyboardLayout To) AutoConvertSelection(string text)
    {
        if (string.IsNullOrEmpty(text))
            return (text, KeyboardLayout.Unknown, KeyboardLayout.Unknown);

        int latin = 0;
        int cyrillic = 0;

        foreach (var ch in text)
        {
            if (IsLatinLetter(ch)) latin++;
            else if (IsCyrillicLetter(ch)) cyrillic++;
        }

        if (latin >= cyrillic)
        {
            return (ConvertEnToRu(text), KeyboardLayout.English, KeyboardLayout.Russian);
        }

        return (ConvertRuToEn(text), KeyboardLayout.Russian, KeyboardLayout.English);
    }

    public static bool IsLatinLetter(char ch) =>
        (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z');

    public static bool IsCyrillicLetter(char ch) =>
        (ch >= 'а' && ch <= 'я') || (ch >= 'А' && ch <= 'Я') || ch == 'ё' || ch == 'Ё';

    public static bool IsEnToRuLetterKey(char ch) =>
        EnToRuMap.TryGetValue(ch, out var ru) && IsCyrillicLetter(ru);

    public static bool IsRuToEnLetterKey(char ch) =>
        RuToEnMap.TryGetValue(ch, out var en) && IsLatinLetter(en);
}
