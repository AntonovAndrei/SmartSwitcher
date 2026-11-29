using System.Text;

namespace SmartSwitcher.Core.Engine;

/// <summary>
/// Russian Ё-ficator backed by the 106k+ unambiguous safe Ё dictionary in DictionaryProvider,
/// preserving exact letter casing and avoiding homographs (e.g., все/всё, небо/нёбо).
/// </summary>
public sealed class YoFicator
{
    private readonly DictionaryProvider _dictionaries;

    public YoFicator(DictionaryProvider dictionaries)
    {
        _dictionaries = dictionaries;
    }

    public bool TryFix(string word, out string fixedWord)
    {
        fixedWord = word;
        if (string.IsNullOrEmpty(word) || word.Length < 2)
            return false;

        if (!word.Contains('е') && !word.Contains('Е'))
            return false;

        var lower = word.ToLowerInvariant();
        if (!_dictionaries.TryGetYoWord(lower, out var target) || target == lower)
            return false;

        fixedWord = PreserveCase(word, target);
        return !string.Equals(word, fixedWord, StringComparison.Ordinal);
    }

    private static string PreserveCase(string original, string replacementLower)
    {
        if (original.Length != replacementLower.Length)
            return replacementLower;

        var sb = new StringBuilder(original.Length);
        for (int i = 0; i < original.Length; i++)
        {
            sb.Append(char.IsUpper(original[i])
                ? char.ToUpperInvariant(replacementLower[i])
                : replacementLower[i]);
        }
        return sb.ToString();
    }
}
