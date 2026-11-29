namespace SmartSwitcher.Core.Engine;

/// <summary>
/// Calibrated statistical character bigram + trigram model backed by corpus log-probabilities
/// from DictionaryProvider, combined with script-validity and impossible-cluster checks.
/// </summary>
public sealed class NgramModel
{
    private const double UnseenBigramPenalty = -4.6;
    private const double UnseenTrigramPenalty = -5.4;

    private static readonly HashSet<char> EnVowels = ['a', 'e', 'i', 'o', 'u', 'y'];
    private static readonly HashSet<char> RuVowels = ['а', 'е', 'ё', 'и', 'о', 'у', 'ы', 'э', 'ю', 'я'];

    private static readonly HashSet<string> ImpossibleEnBigrams = new(StringComparer.Ordinal)
    {
        "jq", "qj", "qx", "xq", "qz", "zq", "vx", "xv", "vz", "zv", "wx", "xw",
        "bx", "cx", "dx", "fx", "gx", "hx", "jx", "kx", "mx", "px", "sx", "tx", "zx",
        "bk", "bq", "cj", "cv", "fq", "fv", "fz", "gq", "gv", "gz", "hj", "hq", "hv",
        "hz", "jb", "jc", "jd", "jf", "jg", "jh", "jk", "jl", "jm", "jn", "jp", "jr",
        "js", "jt", "jv", "jw", "jz", "kq", "kv", "kz", "lq", "mz", "pq", "pv", "pz",
        "qb", "qc", "qd", "qf", "qg", "qh", "qk", "ql", "qm", "qn", "qp", "qr", "qs",
        "qt", "qv", "qw", "qy", "sz", "tq", "tv", "tz", "vb", "vc", "vd", "vf", "vg",
        "vh", "vj", "vk", "vl", "vm", "vn", "vp", "vq", "vr", "vs", "vt", "vw", "wq",
        "wv", "wz", "xb", "xd", "xf", "xg", "xh", "xj", "xk", "xl", "xm", "xn", "xr",
        "xs", "xz", "zb", "zc", "zd", "zf", "zg", "zh", "zj", "zk", "zl", "zm", "zn",
        "zp", "zr", "zs", "zt", "zw"
    };

    private static readonly HashSet<string> ImpossibleRuBigrams = new(StringComparer.Ordinal)
    {
        "йй", "ъъ", "ьь", "ыы", "ёё", "йъ", "йь", "ъй", "ьй", "ъь", "ьъ", "ыъ", "ыь",
        "ъы", "ьы", "ёъ", "ёь", "ъё", "ьё", "эъ", "эь", "ъэ", "ьэ", "аъ", "еъ", "иъ",
        "оъ", "уъ", "юъ", "яъ", "аь", "еь", "иь", "оь", "уь", "юь", "яь", "гъ", "жъ",
        "шъ", "щъ", "цъ", "чъ", "фъ", "пъ", "мъ", "лъ", "цё", "шё", "жё", "щё", "чё",
        "йа", "йу", "йы", "йэ", "йя", "йю", "йё", "шя", "щя", "жя", "чя", "цю", "шю",
        "щю", "жю", "чю", "гы", "кы", "хы", "жы", "шы", "щы", "чы", "фж", "фз", "фш",
        "фщ", "фч", "фц", "хж", "хз", "хш", "хщ", "хч", "хц", "цж", "цз", "цш", "цщ",
        "щж", "щз", "щш", "щч", "щц", "жш", "жщ", "жч", "жц", "шж", "шщ", "шц"
    };

    private readonly DictionaryProvider _dictionaries;

    public NgramModel(DictionaryProvider dictionaries)
    {
        _dictionaries = dictionaries;
    }

    public bool HasImpossibleBigram(string lowerWord, Models.KeyboardLayout layout)
    {
        if (string.IsNullOrEmpty(lowerWord)) return false;

        if (layout == Models.KeyboardLayout.Russian)
        {
            if (lowerWord[0] is 'ь' or 'ъ')
                return true;

            for (int i = 0; i < lowerWord.Length - 1; i++)
            {
                var bg = lowerWord.Substring(i, 2);
                if (ImpossibleRuBigrams.Contains(bg) || bg is "ыь" or "ыъ")
                    return true;
            }
            return false;
        }

        if (layout == Models.KeyboardLayout.English)
        {
            for (int i = 0; i < lowerWord.Length - 1; i++)
            {
                if (ImpossibleEnBigrams.Contains(lowerWord.Substring(i, 2)))
                    return true;
            }
        }

        return false;
    }

    public double ScoreEnglish(string lowerWord)
    {
        if (string.IsNullOrEmpty(lowerWord)) return -20.0;

        double penalty = 0;
        int vowels = 0;
        int consonantRun = 0;
        int maxConsonantRun = 0;

        foreach (char c in lowerWord)
        {
            if (c < 'a' || c > 'z')
            {
                // Characters like ; [ ] ' , . inside an EN token strongly indicate Russian letters (ж х ъ э б ю)
                penalty -= 3.5;
                continue;
            }

            if (EnVowels.Contains(c))
            {
                vowels++;
                consonantRun = 0;
            }
            else
            {
                consonantRun++;
                if (consonantRun > maxConsonantRun) maxConsonantRun = consonantRun;
            }
        }

        if (lowerWord.Length >= 3 && vowels == 0)
            penalty -= 3.2;

        if (maxConsonantRun >= 5)
            penalty -= (maxConsonantRun - 4) * 1.5;

        string padded = $"^{lowerWord}$";
        double bgSum = 0;
        int bgCount = 0;
        for (int i = 0; i < padded.Length - 1; i++)
        {
            var bg = padded.Substring(i, 2);
            bgCount++;
            if (_dictionaries.TryGetEnNgramScore(bg, out var lp))
                bgSum += lp;
            else
                bgSum += UnseenBigramPenalty;

            if (ImpossibleEnBigrams.Contains(bg))
                penalty -= 1.5;
        }

        double tgSum = 0;
        int tgCount = 0;
        for (int i = 0; i < padded.Length - 2; i++)
        {
            var tg = padded.Substring(i, 3);
            tgCount++;
            if (_dictionaries.TryGetEnNgramScore(tg, out var lp))
                tgSum += lp;
            else
                tgSum += UnseenTrigramPenalty;
        }

        double avgBg = bgCount > 0 ? bgSum / bgCount : UnseenBigramPenalty;
        double avgTg = tgCount > 0 ? tgSum / tgCount : UnseenTrigramPenalty;
        return 0.45 * avgBg + 0.55 * avgTg + penalty / Math.Max(1, lowerWord.Length);
    }

    public double ScoreRussian(string lowerWord)
    {
        if (string.IsNullOrEmpty(lowerWord)) return -20.0;

        double penalty = 0;
        int vowels = 0;
        int consonantRun = 0;
        int maxConsonantRun = 0;

        if (lowerWord[0] is 'ъ' or 'ь' or 'ы')
            penalty -= 4.0;

        foreach (char c in lowerWord)
        {
            if (!((c >= 'а' && c <= 'я') || c == 'ё'))
            {
                penalty -= 3.5;
                continue;
            }

            if (RuVowels.Contains(c))
            {
                vowels++;
                consonantRun = 0;
            }
            else
            {
                consonantRun++;
                if (consonantRun > maxConsonantRun) maxConsonantRun = consonantRun;
            }
        }

        if (lowerWord.Length >= 3 && vowels == 0)
            penalty -= 3.0;

        if (maxConsonantRun >= 5)
            penalty -= (maxConsonantRun - 4) * 1.5;

        string padded = $"^{lowerWord}$";
        double bgSum = 0;
        int bgCount = 0;
        for (int i = 0; i < padded.Length - 1; i++)
        {
            var bg = padded.Substring(i, 2);
            bgCount++;
            if (_dictionaries.TryGetRuNgramScore(bg, out var lp))
                bgSum += lp;
            else
                bgSum += UnseenBigramPenalty;

            if (ImpossibleRuBigrams.Contains(bg))
                penalty -= 1.6;
        }

        double tgSum = 0;
        int tgCount = 0;
        for (int i = 0; i < padded.Length - 2; i++)
        {
            var tg = padded.Substring(i, 3);
            tgCount++;
            if (_dictionaries.TryGetRuNgramScore(tg, out var lp))
                tgSum += lp;
            else
                tgSum += UnseenTrigramPenalty;
        }

        double avgBg = bgCount > 0 ? bgSum / bgCount : UnseenBigramPenalty;
        double avgTg = tgCount > 0 ? tgSum / tgCount : UnseenTrigramPenalty;
        return 0.45 * avgBg + 0.55 * avgTg + penalty / Math.Max(1, lowerWord.Length);
    }
}
