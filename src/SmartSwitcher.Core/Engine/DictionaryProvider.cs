using System.Collections.Frozen;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Engine;

/// <summary>
/// Fast O(1) lookup offline dictionaries and statistical n-gram tables loaded from
/// embedded compressed resources (~48.5k RU words, ~38k EN words, ~106k unambiguous Ё pairs).
/// </summary>
public sealed class DictionaryProvider
{
    private static readonly Assembly CoreAssembly = typeof(DictionaryProvider).Assembly;

    private static readonly FrozenSet<string> CoreProtectedWords = new[]
    {
        // Single letters and ultra-common words that must never be added to user exceptions
        "а", "в", "и", "к", "о", "с", "у", "я",
        "не", "на", "но", "да", "он", "мы", "вы", "ты", "он", "она", "оно", "они",
        "что", "это", "как", "так", "для", "при", "про", "или", "если", "привет", "пока", "спасибо",
        "a", "i", "the", "be", "to", "of", "and", "in", "that", "have", "it", "for", "not", "on", "with",
        "he", "as", "you", "do", "at", "this", "but", "his", "by", "from", "hello", "world", "yes", "no"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly FrozenDictionary<string, int> _ruWordRanks;
    private readonly FrozenDictionary<string, int> _enWordRanks;
    private readonly IReadOnlyList<string> _ruTopWords;
    private readonly IReadOnlyList<string> _enTopWords;
    private readonly string[] _ruSortedWords;
    private readonly string[] _enSortedWords;
    private readonly FrozenDictionary<string, string> _yoMap;
    private readonly FrozenDictionary<string, double> _ruNgrams;
    private readonly FrozenDictionary<string, double> _enNgrams;

    public DictionaryProvider()
    {
        (_ruWordRanks, _ruTopWords) = LoadRankedWords("ru_words.txt.gz");
        (_enWordRanks, _enTopWords) = LoadRankedWords("en_words.txt.gz");
        _yoMap = LoadPairMap("ru_yo_safe.txt.gz");
        _ruNgrams = LoadNgramMap("ngrams_ru.txt.gz");
        _enNgrams = LoadNgramMap("ngrams_en.txt.gz");

        _ruSortedWords = BuildSortedUnion(_ruWordRanks.Keys, _yoMap.Keys, _yoMap.Values);
        _enSortedWords = BuildSortedUnion(_enWordRanks.Keys);
    }

    public bool IsRussianWord(string lowerWord) => _ruWordRanks.ContainsKey(lowerWord);
    public bool IsEnglishWord(string lowerWord) => _enWordRanks.ContainsKey(lowerWord);
    public bool TryGetRussianRank(string lowerWord, out int rank) => _ruWordRanks.TryGetValue(lowerWord, out rank);
    public bool TryGetEnglishRank(string lowerWord, out int rank) => _enWordRanks.TryGetValue(lowerWord, out rank);
    public bool HasRussianPrefix(string lowerPrefix) => HasSortedPrefix(_ruSortedWords, lowerPrefix);
    public bool HasEnglishPrefix(string lowerPrefix) => HasSortedPrefix(_enSortedWords, lowerPrefix);

    public bool HasPrefix(string lowerPrefix, KeyboardLayout layout) => layout switch
    {
        KeyboardLayout.Russian => HasRussianPrefix(lowerPrefix),
        KeyboardLayout.English => HasEnglishPrefix(lowerPrefix),
        _ => false
    };

    private static string[] BuildSortedUnion(params IEnumerable<string>[] sources)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var src in sources)
        {
            foreach (var word in src)
            {
                if (!string.IsNullOrWhiteSpace(word))
                    set.Add(word.ToLowerInvariant());
            }
        }
        var arr = set.ToArray();
        Array.Sort(arr, StringComparer.Ordinal);
        return arr;
    }

    private static bool HasSortedPrefix(string[] sortedWords, string lowerPrefix)
    {
        if (string.IsNullOrEmpty(lowerPrefix) || sortedWords.Length == 0)
            return false;

        int idx = Array.BinarySearch(sortedWords, lowerPrefix, StringComparer.Ordinal);
        if (idx >= 0)
            return true;

        int next = ~idx;
        return next < sortedWords.Length &&
               sortedWords[next].StartsWith(lowerPrefix, StringComparison.Ordinal);
    }
    public IReadOnlyList<string> GetTopRussianWords(int count) => _ruTopWords.Take(count).ToArray();
    public IReadOnlyList<string> GetTopEnglishWords(int count) => _enTopWords.Take(count).ToArray();
    public bool TryGetYoWord(string lowerWord, out string yoWord) => _yoMap.TryGetValue(lowerWord, out yoWord!);

    public bool TryGetRuNgramScore(string ngram, out double logProb) => _ruNgrams.TryGetValue(ngram, out logProb);
    public bool TryGetEnNgramScore(string ngram, out double logProb) => _enNgrams.TryGetValue(ngram, out logProb);

    public bool IsCoreProtectedWord(string word)
    {
        var trimmed = word.Trim();
        return trimmed.Length <= 1 || CoreProtectedWords.Contains(trimmed);
    }

    public int RussianWordCount => _ruWordRanks.Count;
    public int EnglishWordCount => _enWordRanks.Count;
    public int YoPairCount => _yoMap.Count;

    private static Stream OpenEmbeddedResource(string fileName)
    {
        var resourceName = CoreAssembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Embedded resource '{fileName}' not found.");

        return CoreAssembly.GetManifestResourceStream(resourceName)
               ?? throw new InvalidOperationException($"Cannot open resource stream '{resourceName}'.");
    }

    private static (FrozenDictionary<string, int> Ranks, IReadOnlyList<string> Ordered) LoadRankedWords(string fileName)
    {
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        var ordered = new List<string>();
        using var stream = OpenEmbeddedResource(fileName);
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz);

        int rank = 0;
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            if (ranks.TryAdd(trimmed, ++rank))
                ordered.Add(trimmed);
        }
        return (ranks.ToFrozenDictionary(StringComparer.Ordinal), ordered);
    }

    private static FrozenDictionary<string, string> LoadPairMap(string fileName)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        using var stream = OpenEmbeddedResource(fileName);
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz);

        while (reader.ReadLine() is { } line)
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0 || tab >= line.Length - 1) continue;
            var key = line[..tab];
            var val = line[(tab + 1)..];
            map[key] = val;
        }
        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static FrozenDictionary<string, double> LoadNgramMap(string fileName)
    {
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        using var stream = OpenEmbeddedResource(fileName);
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz);

        while (reader.ReadLine() is { } line)
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0 || tab >= line.Length - 1) continue;
            var key = line[..tab];
            if (double.TryParse(line[(tab + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
            {
                map[key] = val;
            }
        }
        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
