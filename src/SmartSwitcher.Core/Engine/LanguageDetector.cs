using SmartSwitcher.Core.Layout;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Engine;

public sealed record DetectionResult(
    bool ShouldSwitch,
    KeyboardLayout TargetLayout,
    string ConvertedWord,
    double Confidence,
    string Reason,
    bool IsPasswordForce = false
);

/// <summary>
/// Hybrid language detector modeled after SmartSwitcher:
/// 1. Passwords (>6 chars, mixed classes) in RU -> forced to EN; in EN -> protected.
/// 2. Safety filters (URLs, emails, paths, code identifiers, exceptions).
/// 3. Smart 1-letter Russian word detection ('b' -> 'и', 'B' -> 'И', 'z' -> 'я', plus contextual 1-letter prepositions).
/// 4. Trailing punctuation awareness in EN layout (e.g. "hello," stays EN; "ghbdtn," -> "привет,"; "k.,k." -> "люблю").
/// 5. Fast 48.5k RU / 38k EN dictionary lookup.
/// 6. Calibrated bigram+trigram log-likelihood model with conservative margin + context bias.
/// </summary>
public sealed class LanguageDetector
{
    private static readonly HashSet<string> ProtectedRealOriginals = new(StringComparer.Ordinal)
    {
        // Real English words/abbreviations whose converted RU form is also in the dictionary
        "vs", "dj", "tv", "ha", "by", "her", "here", "key", "keys", "cat", "bob", "fit", "herb",
        "ok", "of", "we", "if", "at", "he", "it", "no", "on", "in", "is", "to", "do", "be", "so",
        "up", "my", "me", "or", "an", "as", "us",
        // Real Russian words whose converted EN form is also in the dictionary
        "ем", "рук", "руки", "руку", "ищи", "луны", "мы", "ли", "во", "еще", "ещё",
        "ты", "вы", "да", "не", "на", "но", "по", "то", "от", "до", "ну", "ни", "со", "ко",
        "из", "им", "ей", "ее", "её", "он", "за", "бы", "же", "их", "об", "шеф"
    };

    private readonly DictionaryProvider _dictionaries;
    private readonly NgramModel _ngram;
    private readonly HashSet<string> _sessionIgnoredWords = new(StringComparer.OrdinalIgnoreCase);

    public LanguageDetector(DictionaryProvider dictionaries)
    {
        _dictionaries = dictionaries;
        _ngram = new NgramModel(dictionaries);
    }

    public void LearnIgnoredWord(string word)
    {
        if (!string.IsNullOrWhiteSpace(word) && !_dictionaries.IsCoreProtectedWord(word))
            _sessionIgnoredWords.Add(word.Trim());
    }

    public void ClearSessionMemory() => _sessionIgnoredWords.Clear();

    public DetectionResult Analyze(
        string word,
        KeyboardLayout currentLayout,
        AppSettings settings,
        KeyboardLayout recentContextLayout = KeyboardLayout.Unknown,
        char trailingSeparator = ' ')
    {
        if (string.IsNullOrWhiteSpace(word) || currentLayout == KeyboardLayout.Unknown)
            return NoSwitch("Empty or unknown layout");

        var trimmed = word.Trim();
        if (trimmed.Length < Math.Max(1, settings.MinAutoSwitchWordLength))
            return NoSwitch("Too short");

        // 1. Password heuristic (SmartSwitcher rule: force RU passwords into EN; never switch EN passwords)
        if (settings.PasswordProtectionEnabled && PasswordHeuristic.IsPasswordLike(trimmed))
        {
            if (currentLayout == KeyboardLayout.Russian && settings.AutoSwitchPasswordsToEn)
            {
                var enPass = LayoutMapper.ConvertRuToEn(trimmed);
                if (!string.Equals(enPass, trimmed, StringComparison.Ordinal))
                {
                    return new DetectionResult(
                        true,
                        KeyboardLayout.English,
                        enPass,
                        0.99,
                        "Password auto-switched to EN",
                        IsPasswordForce: true);
                }
            }

            return NoSwitch("Protected password");
        }

        // 2. Exceptions (user manual + persisted learned + session undo memory)
        if (IsInExceptions(trimmed, settings))
            return NoSwitch("Exception word");

        // 3. Single-character words (e.g. 'b' -> 'и', 'B' -> 'И', 'e' -> 'у')
        if (trimmed.Length == 1)
        {
            return AnalyzeSingleChar(trimmed[0], currentLayout, recentContextLayout, trailingSeparator);
        }

        // 4. Code, URLs, emails, paths, digits
        if (settings.PasswordProtectionEnabled && PasswordHeuristic.IsCodeOrUrlOrProtected(trimmed))
            return NoSwitch("Protected token (code/url/digits)");

        var targetLayout = currentLayout == KeyboardLayout.English
            ? KeyboardLayout.Russian
            : KeyboardLayout.English;

        var converted = LayoutMapper.Convert(trimmed, currentLayout, targetLayout);
        if (string.Equals(converted, trimmed, StringComparison.Ordinal))
            return NoSwitch("No layout difference");

        var lowerOrig = trimmed.ToLowerInvariant();
        var lowerConv = converted.ToLowerInvariant();

        // 5. Handle trailing '.' or ',' in EN layout:
        //    - If user wrote valid English with punctuation ("hello," or "world."), DO NOT switch
        //      (unless stem itself is an EN/RU collision token that resolves strongly to Russian, e.g. "tot," -> "еще,").
        //    - If full EN->RU conversion IS a valid Russian word (e.g. "k.,k." -> "люблю"), switch the full token!
        //    - Otherwise if stem without trailing '.' or ',' converts cleanly to RU ("ghbdtn," -> "привет,"), switch stem + preserve punctuation!
        if (currentLayout == KeyboardLayout.English && trimmed.Length >= 3 && trimmed[^1] is '.' or ',')
        {
            var stem = trimmed[..^1];
            var lowerStem = stem.ToLowerInvariant();

            if (_dictionaries.TryGetEnglishRank(lowerStem, out int enStemRank) &&
                !ShouldOverrideCollision(stem, lowerStem, KeyboardLayout.English, LayoutMapper.ConvertEnToRu(lowerStem), KeyboardLayout.Russian, recentContextLayout, out _))
            {
                bool strongerRuFullWord = !stem.All(char.IsUpper)
                    && _dictionaries.TryGetRussianRank(lowerConv, out int ruFullRank)
                    && ruFullRank <= 1500
                    && enStemRank >= Math.Max(2000, ruFullRank * 10);

                if (!strongerRuFullWord)
                    return NoSwitch("Valid English word with trailing punctuation");
            }

            if (_dictionaries.IsRussianWord(lowerConv))
                return new DetectionResult(true, targetLayout, converted, 0.98, "Dictionary match (with mapped punctuation)");

            var convertedStem = LayoutMapper.ConvertEnToRu(stem);
            if (_dictionaries.IsRussianWord(convertedStem.ToLowerInvariant()))
                return new DetectionResult(true, targetLayout, convertedStem + trimmed[^1], 0.96, "Dictionary stem + punctuation");
        }

        // 6. Exact dictionary lookup with frequency-rank awareness
        bool origInDict = TryGetRank(lowerOrig, currentLayout, out int origRank);
        bool convInDict = TryGetRank(lowerConv, targetLayout, out int convRank);

        if (origInDict && !convInDict)
            return NoSwitch("Original is a valid dictionary word");

        if (!origInDict && convInDict)
        {
            // For 2-char words: always switch top-2500 everyday words (e.g. "ns" -> "ты", "ye" -> "ну", "ше" -> "it", "ру" -> "he").
            // Only apply the stricter n-gram confidence guard on rare/abbreviated 2-char target words (rank > 2500).
            if (trimmed.Length == 2 && convRank > 2500)
            {
                double origS = ScoreForLayout(lowerOrig, currentLayout);
                double convS = ScoreForLayout(lowerConv, targetLayout);
                if (convS - origS < 0.35 && recentContextLayout != targetLayout && !ContainsMappedPunctuation(trimmed, currentLayout))
                    return NoSwitch("2-char word low confidence");
            }

            return new DetectionResult(true, targetLayout, converted, 0.98, "Dictionary match");
        }

        if (origInDict && convInDict)
        {
            if (ShouldOverrideCollision(trimmed, lowerOrig, currentLayout, lowerConv, targetLayout, recentContextLayout, out var collisionReason))
                return new DetectionResult(true, targetLayout, converted, 0.93, collisionReason);

            // Real collision (e.g., "of" <-> "ща", unless rank-overridden, or "here" <-> "руку"): preserve user's layout!
            return NoSwitch("Both layouts valid (collision)");
        }

        // 7. Out-of-vocabulary statistical bigram + trigram check (words >= 3 chars)
        if (trimmed.Length < 3)
            return NoSwitch("Short non-dictionary word");

        double origScore = ScoreForLayout(lowerOrig, currentLayout);
        double convScore = ScoreForLayout(lowerConv, targetLayout);

        double contextBonus = recentContextLayout == targetLayout ? 0.30 : 0.0;
        double punctBonus = ContainsMappedPunctuation(trimmed, currentLayout) ? 1.40 : 0.0;

        double margin = (convScore + contextBonus + punctBonus) - origScore;
        double requiredMargin = trimmed.Length <= 4 ? 1.15 : 0.85;

        if (convScore > -3.15 && margin >= requiredMargin)
        {
            double confidence = Math.Clamp(0.68 + (margin - requiredMargin) * 0.12, 0.68, 0.95);
            return new DetectionResult(true, targetLayout, converted, confidence, $"N-gram model (margin={margin:F2})");
        }

        return NoSwitch($"Below threshold (orig={origScore:F2}, conv={convScore:F2}, margin={margin:F2})");
    }

    /// <summary>
    /// High-precision mid-word detector triggered while still typing (before Space),
    /// e.g., converting "Ыьфке" -> "Smart" mid-way through "SmartSwitcher" when the prefix
    /// cannot possibly begin any valid word in the active layout.
    /// </summary>
    public DetectionResult AnalyzePartial(
        string prefix,
        KeyboardLayout currentLayout,
        AppSettings settings,
        KeyboardLayout recentContextLayout = KeyboardLayout.Unknown)
    {
        if (string.IsNullOrEmpty(prefix) || prefix.Length < 5 || currentLayout == KeyboardLayout.Unknown)
            return NoSwitch("Too short for partial detection");

        if (prefix[0] == '.')
            return NoSwitch("Leading dot (extension/hidden name)");

        if (IsInExceptionsOrPrefix(prefix, settings))
            return NoSwitch("Matches exception prefix");

        if (settings.PasswordProtectionEnabled && PasswordHeuristic.IsPasswordLike(prefix))
            return NoSwitch("Protected password prefix");

        foreach (char c in prefix)
        {
            if (char.IsDigit(c))
                return NoSwitch("Contains digit");

            if (currentLayout == KeyboardLayout.English)
            {
                if (!LayoutMapper.IsLatinLetter(c) && !LayoutMapper.IsEnToRuLetterKey(c))
                    return NoSwitch("Contains non-layout symbol");
            }
            else if (currentLayout == KeyboardLayout.Russian)
            {
                if (!LayoutMapper.IsCyrillicLetter(c))
                    return NoSwitch("Contains non-Cyrillic character");
            }
        }

        // Guard file names or comma-joined valid English words ("index.html", "hello,world")
        if (currentLayout == KeyboardLayout.English)
        {
            int punctIdx = prefix.IndexOfAny(['.', ',']);
            if (punctIdx >= 2 && _dictionaries.IsEnglishWord(prefix[..punctIdx].ToLowerInvariant()))
                return NoSwitch("Valid English stem before punctuation");
        }

        // Guard short uppercase acronyms (API, HTTPS, MYSQL, ASCII)
        int letterCount = 0;
        bool allUpper = true;
        foreach (char c in prefix)
        {
            if (char.IsLetter(c))
            {
                letterCount++;
                if (!char.IsUpper(c))
                {
                    allUpper = false;
                    break;
                }
            }
        }
        if (allUpper && letterCount > 0 && prefix.Length < 6)
            return NoSwitch("Short uppercase acronym");

        var lowerOrig = prefix.ToLowerInvariant();

        // Golden prefix guard: if ANY valid dictionary word in currentLayout starts with this prefix, never interrupt typing!
        if (_dictionaries.HasPrefix(lowerOrig, currentLayout))
            return NoSwitch("Valid dictionary prefix in current layout");

        var targetLayout = currentLayout == KeyboardLayout.English
            ? KeyboardLayout.Russian
            : KeyboardLayout.English;

        var converted = LayoutMapper.Convert(prefix, currentLayout, targetLayout);
        if (string.Equals(converted, prefix, StringComparison.Ordinal))
            return NoSwitch("No layout difference");

        var lowerConv = converted.ToLowerInvariant();
        double origScore = ScoreForLayout(lowerOrig, currentLayout);
        double convScore = ScoreForLayout(lowerConv, targetLayout);
        bool impossibleOrig = _ngram.HasImpossibleBigram(lowerOrig, currentLayout);
        bool hasMappedPunct = ContainsMappedPunctuation(prefix, currentLayout);

        // Path 1: Complete valid target word (e.g. "Ыьфке" -> "Smart", "руддщ" -> "hello")
        if (TryGetRank(lowerConv, targetLayout, out int convRank) &&
            (convRank <= 30000 || impossibleOrig || hasMappedPunct || (convScore - origScore) >= 0.90))
        {
            return new DetectionResult(true, targetLayout, converted, 0.96, "Partial exact word match");
        }

        // Path 2: Valid target dictionary prefix (e.g. "ghbdt" -> "приве", "cgfcb" -> "спаси")
        if (_dictionaries.HasPrefix(lowerConv, targetLayout) &&
            (impossibleOrig || hasMappedPunct || (convScore > -2.80 && origScore < -3.30 && (convScore - origScore) >= 1.25)))
        {
            return new DetectionResult(true, targetLayout, converted, 0.92, "Partial dictionary prefix match");
        }

        // Path 3: Mid-word CamelCase compound split (e.g. "ьнЕуые" -> "myTest", "пуеГыук" -> "getUser")
        if (origScore < -3.20)
        {
            for (int idx = 2; idx <= prefix.Length - 2; idx++)
            {
                char splitCh = prefix[idx];
                char mappedSplitCh = converted[idx];
                if (!char.IsUpper(splitCh) && !char.IsUpper(mappedSplitCh))
                    continue;

                var c1 = LayoutMapper.Convert(prefix[..idx], currentLayout, targetLayout).ToLowerInvariant();
                var seg2 = prefix[idx..];
                var c2 = LayoutMapper.Convert(seg2, currentLayout, targetLayout).ToLowerInvariant();

                if (TryGetRank(c1, targetLayout, out _) &&
                    (TryGetRank(c2, targetLayout, out _) || (seg2.Length >= 3 && _dictionaries.HasPrefix(c2, targetLayout))))
                {
                    return new DetectionResult(true, targetLayout, converted, 0.90, "Partial camelCase split match");
                }
            }
        }

        return NoSwitch("Partial prefix does not cross confidence threshold");
    }

    private bool IsInExceptionsOrPrefix(string token, AppSettings settings)
    {
        if (IsInExceptions(token, settings))
            return true;

        foreach (var ex in _sessionIgnoredWords)
        {
            if (ex.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (var ex in settings.ExceptionWords)
        {
            if (ex.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (var ex in settings.LearnedExceptionWords)
        {
            if (ex.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public bool IsIgnoredOrException(string token, AppSettings settings) =>
        IsInExceptions(token, settings);

    private static DetectionResult AnalyzeSingleChar(
        char ch,
        KeyboardLayout currentLayout,
        KeyboardLayout recentContextLayout,
        char trailingSeparator)
    {
        // Guard against list markers / hyphenated prefixes / equations like "b)", "b.", "e-", "e="
        if (trailingSeparator is ')' or '.' or '-' or '=' or '/' or '\\' or ':')
            return NoSwitch("Single char list marker/symbol");

        if (currentLayout == KeyboardLayout.English)
        {
            // 'b'/'B' -> 'и'/'И', 'z'/'Z' -> 'я'/'Я', and 'e' -> 'у' virtually never stand alone in English
            // (list/symbol separators are guarded above), while being ultra-common Russian words (#1, #5, #16).
            if (ch is 'b' or 'B' or 'z' or 'Z' or 'e')
            {
                var conv = LayoutMapper.ConvertEnToRu(ch.ToString());
                return new DetectionResult(true, KeyboardLayout.Russian, conv, 0.95, $"Single-letter RU word '{conv}'");
            }

            // Uppercase 'E' -> 'У' when not inside active English context (so "Vitamin E is good" stays EN)
            if (ch == 'E' && recentContextLayout != KeyboardLayout.English)
            {
                var conv = LayoutMapper.ConvertEnToRu("E");
                return new DetectionResult(true, KeyboardLayout.Russian, conv, 0.92, $"Single-letter RU word '{conv}'");
            }

            // Other 1-letter Russian prepositions/pronouns ('в', 'к', 'с', 'о', 'а') in active Russian context
            if (recentContextLayout == KeyboardLayout.Russian &&
                ch is 'd' or 'D' or 'r' or 'R' or 'c' or 'C' or 'j' or 'J' or 'f' or 'F')
            {
                var conv = LayoutMapper.ConvertEnToRu(ch.ToString());
                return new DetectionResult(true, KeyboardLayout.Russian, conv, 0.88, $"Contextual 1-letter RU word '{conv}'");
            }

            return NoSwitch("English 1-letter word/abbreviation");
        }

        if (currentLayout == KeyboardLayout.Russian)
        {
            // Never switch valid 1-letter Russian words ('а', 'в', 'и', 'к', 'о', 'с', 'у', 'я').
            // 'ш'/'Ш' -> 'i'/'I' and 'ф'/'Ф' -> 'a'/'A' are never standalone Russian words,
            // so convert them unless inside active Russian text (e.g. "буква ш").
            if (recentContextLayout != KeyboardLayout.Russian && ch is 'ф' or 'Ф' or 'ш' or 'Ш')
            {
                var conv = LayoutMapper.ConvertRuToEn(ch.ToString());
                return new DetectionResult(true, KeyboardLayout.English, conv, 0.88, $"Single-letter EN word '{conv}'");
            }
        }

        return NoSwitch("1-letter word preserved");
    }

    private bool IsInExceptions(string token, AppSettings settings)
    {
        if (_sessionIgnoredWords.Contains(token))
            return true;

        foreach (var ex in settings.ExceptionWords)
        {
            if (string.Equals(ex, token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (var ex in settings.LearnedExceptionWords)
        {
            if (string.Equals(ex, token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private bool TryGetRank(string lowerWord, KeyboardLayout layout, out int rank)
    {
        switch (layout)
        {
            case KeyboardLayout.Russian:
                return _dictionaries.TryGetRussianRank(lowerWord, out rank);
            case KeyboardLayout.English:
                return _dictionaries.TryGetEnglishRank(lowerWord, out rank);
            default:
                rank = 0;
                return false;
        }
    }

    private bool ShouldOverrideCollision(
        string originalToken,
        string lowerOrig,
        KeyboardLayout currentLayout,
        string lowerConv,
        KeyboardLayout targetLayout,
        KeyboardLayout recentContextLayout,
        out string reason)
    {
        reason = string.Empty;

        if (!TryGetRank(lowerOrig, currentLayout, out int origRank) ||
            !TryGetRank(lowerConv, targetLayout, out int convRank))
        {
            return false;
        }

        // Case A: Contextual override for "vs" <-> "мы" (#11 RU vs #6247 EN) and "dj" <-> "во" (#144 RU vs #6187 EN).
        // Preserve uppercase acronyms ("VS", "DJ") and English context ("React vs Vue", "Batman vs Superman").
        if (currentLayout == KeyboardLayout.English &&
            (lowerOrig == "vs" || lowerOrig == "dj") &&
            !originalToken.All(char.IsUpper) &&
            recentContextLayout != KeyboardLayout.English)
        {
            reason = $"Contextual collision override ({lowerOrig} -> {lowerConv})";
            return true;
        }

        // Case A2: Lowercase/Titlecase "рф" (#2621 RU) is almost always "ha" (#576 EN), while uppercase "РФ" stays Russian
        if (currentLayout == KeyboardLayout.Russian &&
            lowerOrig == "рф" &&
            !originalToken.All(char.IsUpper) &&
            recentContextLayout != KeyboardLayout.Russian)
        {
            reason = "Lowercase collision override (рф -> ha)";
            return true;
        }

        // Case B: Original token is a rare/junk subtitle artifact ("tot" #22256, "kb" #6248, "ita" #37255, "ща" #2576, "цу" #2630, ...)
        // while the converted word is an everyday top-1500 word at least 10x more common.
        if (!ProtectedRealOriginals.Contains(lowerOrig) &&
            convRank <= 1500 &&
            origRank >= Math.Max(2000, convRank * 10))
        {
            reason = $"Frequency collision override (orig#{origRank} vs conv#{convRank})";
            return true;
        }

        return false;
    }

    private double ScoreForLayout(string lowerWord, KeyboardLayout layout) =>
        layout switch
        {
            KeyboardLayout.Russian => _ngram.ScoreRussian(lowerWord),
            KeyboardLayout.English => _ngram.ScoreEnglish(lowerWord),
            _ => -20.0
        };

    private static bool ContainsMappedPunctuation(string word, KeyboardLayout currentLayout)
    {
        if (currentLayout != KeyboardLayout.English)
            return false;

        return word.IndexOfAny([';', '\'', '[', ']', ',', '.', '`', ':', '"', '{', '}', '<', '>', '~']) >= 0;
    }

    private static DetectionResult NoSwitch(string reason) =>
        new(false, KeyboardLayout.Unknown, string.Empty, 0.0, reason);
}
