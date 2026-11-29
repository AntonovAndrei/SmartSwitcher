using System.Text;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Engine;

/// <summary>
/// Handles accidental CapsLock inversion fixes ("пРИВЕТ" -> "Привет")
/// and three-state selection case cycling ("привет мир" -> "Привет мир" -> "ПРИВЕТ МИР").
/// </summary>
public static class CaseAndCapsEngine
{
    public static bool TryFixInvertedCapsLock(string word, bool capsLockOn, AppSettings settings, out string fixedWord)
    {
        fixedWord = word;
        if (!capsLockOn || !settings.AutoFixCapsLockEnabled || string.IsNullOrEmpty(word))
            return false;

        foreach (var ex in settings.ExceptionWords)
        {
            if (string.Equals(ex, word, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        foreach (var ex in settings.LearnedExceptionWords)
        {
            if (string.Equals(ex, word, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        int letterCount = 0;
        bool firstLetterLower = false;
        bool allRemainingUpper = true;

        foreach (char c in word)
        {
            if (!char.IsLetter(c))
                continue;

            if (letterCount == 0)
            {
                firstLetterLower = char.IsLower(c);
                if (!firstLetterLower)
                    return false;
            }
            else if (!char.IsUpper(c))
            {
                allRemainingUpper = false;
                break;
            }

            letterCount++;
        }

        if (letterCount < 3 || !firstLetterLower || !allRemainingUpper)
            return false;

        var sb = new StringBuilder(word.Length);
        bool seenFirstLetter = false;
        foreach (char c in word)
        {
            if (!char.IsLetter(c))
            {
                sb.Append(c);
                continue;
            }

            if (!seenFirstLetter)
            {
                sb.Append(char.ToUpperInvariant(c));
                seenFirstLetter = true;
            }
            else
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }

        fixedWord = sb.ToString();
        return !string.Equals(fixedWord, word, StringComparison.Ordinal);
    }

    public static string CycleCase(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        bool hasLetters = false;
        bool allUpper = true;
        bool allLower = true;

        foreach (char c in text)
        {
            if (!char.IsLetter(c))
                continue;

            hasLetters = true;
            if (!char.IsUpper(c)) allUpper = false;
            if (!char.IsLower(c)) allLower = false;
        }

        if (!hasLetters)
            return text;

        if (allUpper)
            return text.ToLowerInvariant();

        if (allLower)
            return ToSentenceCase(text);

        return text.ToUpperInvariant();
    }

    private static string ToSentenceCase(string text)
    {
        var sb = new StringBuilder(text.Length);
        bool capitalizeNext = true;

        foreach (char c in text)
        {
            if (char.IsLetter(c))
            {
                sb.Append(capitalizeNext ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
                capitalizeNext = false;
            }
            else
            {
                sb.Append(c);
                if (c is '.' or '!' or '?' or '\n' or '\r')
                    capitalizeNext = true;
            }
        }

        return sb.ToString();
    }
}
