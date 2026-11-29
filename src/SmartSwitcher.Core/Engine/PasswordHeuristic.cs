using System.Text.RegularExpressions;
using SmartSwitcher.Core.Layout;

namespace SmartSwitcher.Core.Engine;

public static partial class PasswordHeuristic
{
    [GeneratedRegex(@"^(https?://|ftp://|www\.|mailto:)", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRegex();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"^[a-zA-Z]:\\|^/[a-zA-Z0-9._-]+/")]
    private static partial Regex PathRegex();

    [GeneratedRegex(@"^[0-9a-fA-F]{8,}$")]
    private static partial Regex HexRegex();

    /// <summary>
    /// Returns true when token is a password (> 6 chars and mixes at least 3 character classes
    /// among lowercase, uppercase, digits, and special symbols — or has digits + symbols + letters).
    /// Matches SmartSwitcher's rule: passwords typed in RU are converted to EN; passwords in EN are never switched.
    /// </summary>
    public static bool IsPasswordLike(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length <= 6)
            return false;

        if (UrlRegex().IsMatch(token) || EmailRegex().IsMatch(token) || PathRegex().IsMatch(token))
            return false;

        bool hasLower = false;
        bool hasUpper = false;
        bool hasDigit = false;
        bool hasSymbol = false;

        foreach (char c in token)
        {
            if (char.IsDigit(c))
            {
                hasDigit = true;
            }
            else if (char.IsLetter(c))
            {
                if (char.IsUpper(c)) hasUpper = true;
                else hasLower = true;
            }
            else if (!char.IsWhiteSpace(c))
            {
                hasSymbol = true;
            }
        }

        int classes = (hasLower ? 1 : 0) + (hasUpper ? 1 : 0) + (hasDigit ? 1 : 0) + (hasSymbol ? 1 : 0);

        // Must have digit or symbol + at least 3 distinct character classes (prevents false triggers on regular words or "ПРивет!")
        if (!((hasDigit || hasSymbol) && classes >= 3))
            return false;

        // Capitalized Russian words typed in EN layout often contain mapped letters like , . ; ' [ ] < > : " { } ~
        // (e.g. "Cgfcb,j" -> "Спасибо", "Gj;fkeqcnf" -> "Пожалуйста", "Gjybvf." -> "Понимаю", "<jkmit" -> "Больше").
        // Do NOT confuse them with passwords if every character maps cleanly to a Cyrillic letter!
        if (!hasDigit && IsPureEnToRuCyrillicWord(token))
            return false;

        return true;
    }

    /// <summary>
    /// Returns true when the token maps strictly to Cyrillic letters under EN -> RU conversion
    /// (allowing mapped Russian keys like , . ; ' [ ] &lt; &gt; : " { } ~), without digits.
    /// </summary>
    public static bool IsPureEnToRuCyrillicWord(string token)
    {
        if (string.IsNullOrEmpty(token))
            return false;

        foreach (char c in token)
        {
            if (LayoutMapper.IsLatinLetter(c))
                continue;
            if (LayoutMapper.IsEnToRuLetterKey(c))
                continue;
            return false;
        }

        var ru = LayoutMapper.ConvertEnToRu(token);
        foreach (char c in ru)
        {
            if (!LayoutMapper.IsCyrillicLetter(c))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Returns true if the token is a URL, email, file path, hex string, snake_case, Latin camelCase,
    /// or contains digits/special characters outside normal layout-mapped Russian letters.
    /// </summary>
    public static bool IsCodeOrUrlOrProtected(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return true;

        if (UrlRegex().IsMatch(token) || EmailRegex().IsMatch(token) ||
            PathRegex().IsMatch(token) || HexRegex().IsMatch(token))
            return true;

        // Pure digits or numeric tokens like v2, x64, 123px
        bool hasDigit = false;
        bool hasUpper = false;
        bool hasLower = false;
        bool hasOtherSpecial = false;
        bool hasAngleBracket = false;
        int latinUpperCount = 0;
        int lowerToUpperTransitions = 0;
        int multiUpperToLowerTransitions = 0;
        bool? lastLatinCaseWasUpper = null;

        for (int i = 0; i < token.Length; i++)
        {
            char c = token[i];
            if (char.IsDigit(c))
            {
                hasDigit = true;
            }
            else if (char.IsUpper(c))
            {
                hasUpper = true;
                if (LayoutMapper.IsLatinLetter(c))
                {
                    latinUpperCount++;
                    if (lastLatinCaseWasUpper == false)
                        lowerToUpperTransitions++;
                    lastLatinCaseWasUpper = true;
                }
            }
            else if (char.IsLower(c))
            {
                hasLower = true;
                if (LayoutMapper.IsLatinLetter(c))
                {
                    if (lastLatinCaseWasUpper == true && latinUpperCount >= 2)
                        multiUpperToLowerTransitions++;
                    lastLatinCaseWasUpper = false;
                }
            }
            else
            {
                // Always treat code/path/math operators as protected tokens
                if (c is '_' or '\\' or '/' or '@' or '=' or '$' or '%' or '*' or '+' or '|')
                    return true;

                // '<' and '>' correspond to uppercase Russian 'Б' and 'Ю' on EN keyboard
                if (c is '<' or '>')
                {
                    hasAngleBracket = true;
                    continue;
                }

                // Allow punctuation that corresponds to Russian letters on EN keyboard: ; ' [ ] , . ` : " { } ~
                if (c is not (';' or '\'' or '[' or ']' or ',' or '.' or '`' or ':' or '"' or '{' or '}' or '~' or '-'))
                    hasOtherSpecial = true;
            }
        }

        if (hasDigit || hasOtherSpecial)
            return true;

        if (hasAngleBracket)
        {
            // Permit '<'/' >' ONLY when representing uppercase 'Б'/'Ю' in a Russian word
            // (either capitalized at index 0 like "<eltn" -> "Будет", ">hbq" -> "Юрий",
            //  or inside all-uppercase Russian text like "<ELTN" -> "БУДЕТ", "RK>X" -> "КЛЮЧ").
            if (!IsPureEnToRuCyrillicWord(token))
                return true;

            var ru = LayoutMapper.ConvertEnToRu(token);
            bool validInitialCap = (token[0] is '<' or '>') && !ru.Skip(1).Any(char.IsUpper);
            bool validAllCaps = ru.All(char.IsUpper);
            if (!validInitialCap && !validAllCaps)
                return true;
        }

        // Latin camelCase / PascalCase identifier (e.g. getUserId, MyClass)
        if (lowerToUpperTransitions >= 1 && token.Length >= 4)
            return true;

        // Mixed upper/lower erratic casing or acronym prefixes (e.g., aBcDeF, HTTPServer)
        if (token.Length > 6 && hasUpper && hasLower && (lowerToUpperTransitions + multiUpperToLowerTransitions) >= 2)
            return true;

        return false;
    }
}
