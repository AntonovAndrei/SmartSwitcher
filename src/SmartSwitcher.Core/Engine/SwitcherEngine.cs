using System.Text;
using SmartSwitcher.Core.Layout;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Engine;

public sealed record EngineCommand(
    SwitchActionType ActionType,
    int BackspaceCount,
    string ReplacementText,
    KeyboardLayout FromLayout,
    KeyboardLayout ToLayout,
    string OriginalWord,
    bool SwitchSystemLayout,
    bool SuppressTriggerKey = false,
    bool TurnOffCapsLock = false
);

public sealed record UndoRecord(
    string OriginalWord,
    string ReplacedWord,
    KeyboardLayout OriginalLayout,
    KeyboardLayout NewLayout,
    string TrailingSeparator,
    SwitchActionType ActionType,
    DateTime Timestamp,
    string PrefixOriginal = "",
    string PrefixReplaced = ""
);

/// <summary>
/// Core state machine of SmartSwitcher:
/// - Tracks current typed word & last committed word
/// - Runs: Password RU->EN -> AutoSwitch -> Smart Tricks -> Ё-ficator -> TypoCorrector
/// - Supports atomic SuppressTriggerKey replacement (eliminating Backspace+space races)
/// - Implements SmartSwitcher Backspace auto-learning & DoubleShift/Pause Undo
/// </summary>
public sealed class SwitcherEngine
{
    private readonly DictionaryProvider _dictionaries;
    private readonly LanguageDetector _detector;
    private readonly TypoCorrector _typoCorrector;
    private readonly SmartTricksEngine _tricksEngine;
    private readonly YoFicator _yoFicator;
    private readonly StringBuilder _currentWord = new();

    private string _lastCommittedWord = string.Empty;
    private string _lastCommittedSeparator = string.Empty;
    private KeyboardLayout _lastCommittedLayout = KeyboardLayout.Unknown;
    private KeyboardLayout _recentContextLayout = KeyboardLayout.Unknown;
    private bool _midWordSwitchedInCurrentToken;
    private PendingSingleChar? _pendingSingleChar;
    private UndoRecord? _lastUndo;

    private sealed record PendingSingleChar(
        string OriginalChar,
        string Separator,
        KeyboardLayout OriginalLayout,
        DateTime Timestamp);

    // Backspace auto-learning tracking (SmartSwitcher behavior)
    private UndoRecord? _backspaceLearningCandidate;
    private int _backspacesSinceAutoSwitch;

    public bool IsPaused { get; private set; }
    public AppSettings Settings { get; private set; }

    public event Action<string>? OnWordLearned;

    public SwitcherEngine(AppSettings settings, DictionaryProvider? dictionaries = null)
    {
        Settings = settings;
        _dictionaries = dictionaries ?? new DictionaryProvider();
        _detector = new LanguageDetector(_dictionaries);
        _typoCorrector = new TypoCorrector(_dictionaries);
        _tricksEngine = new SmartTricksEngine(_dictionaries);
        _yoFicator = new YoFicator(_dictionaries);
    }

    public void UpdateSettings(AppSettings settings) => Settings = settings;

    public bool TogglePause()
    {
        IsPaused = !IsPaused;
        ResetBuffer();
        return IsPaused;
    }

    public void SetPaused(bool paused)
    {
        IsPaused = paused;
        if (paused) ResetBuffer();
    }

    public void ResetBuffer()
    {
        _currentWord.Clear();
        _midWordSwitchedInCurrentToken = false;
        _pendingSingleChar = null;
    }

    public void OnContextReset()
    {
        _currentWord.Clear();
        _midWordSwitchedInCurrentToken = false;
        _pendingSingleChar = null;
        _lastCommittedWord = string.Empty;
        _lastCommittedSeparator = string.Empty;
        _lastUndo = null;
        _backspaceLearningCandidate = null;
        _backspacesSinceAutoSwitch = 0;
    }

    public void OnBackspace()
    {
        if (_currentWord.Length > 0)
        {
            _currentWord.Length--;
            if (_currentWord.Length == 0)
                _midWordSwitchedInCurrentToken = false;
        }
        else
        {
            _midWordSwitchedInCurrentToken = false;
            _pendingSingleChar = null;
            _lastCommittedWord = string.Empty;
            _lastCommittedSeparator = string.Empty;
            _lastUndo = null;
        }

        if (_backspaceLearningCandidate is not null)
        {
            _backspacesSinceAutoSwitch++;
            if ((DateTime.UtcNow - _backspaceLearningCandidate.Timestamp).TotalSeconds > 25)
            {
                _backspaceLearningCandidate = null;
                _backspacesSinceAutoSwitch = 0;
            }
        }
    }

    /// <summary>
    /// Feeds a typed character into the engine.
    /// When triggered on a word boundary, SuppressTriggerKey=true tells the hook to swallow
    /// the triggering separator key so BackspaceCount == word.Length with zero race condition.
    /// </summary>
    public EngineCommand? OnCharacterTyped(char ch, KeyboardLayout currentLayout, bool isExcludedContext, bool capsLockOn = false)
    {
        if (isExcludedContext)
        {
            ResetBuffer();
            return null;
        }

        if (IsWordBoundary(ch, currentLayout))
        {
            var word = _currentWord.ToString();
            _currentWord.Clear();
            _midWordSwitchedInCurrentToken = false;

            if (string.IsNullOrEmpty(word))
            {
                _pendingSingleChar = null;
                return null;
            }

            // Check if user erased the previous auto-switched word with Backspace and retyped original!
            if (_backspaceLearningCandidate is not null &&
                _backspacesSinceAutoSwitch >= _backspaceLearningCandidate.ReplacedWord.Length &&
                string.Equals(word, _backspaceLearningCandidate.OriginalWord, StringComparison.OrdinalIgnoreCase))
            {
                var learned = _backspaceLearningCandidate.OriginalWord;
                _backspaceLearningCandidate = null;
                _backspacesSinceAutoSwitch = 0;
                _pendingSingleChar = null;
                if (learned.Length >= 2 && !_dictionaries.IsCoreProtectedWord(learned))
                {
                    _detector.LearnIgnoredWord(learned);
                    OnWordLearned?.Invoke(learned);
                }
                // Do NOT auto-switch this newly learned word!
                _lastCommittedWord = word;
                _lastCommittedSeparator = ch.ToString();
                _lastCommittedLayout = currentLayout;
                _recentContextLayout = currentLayout;
                return null;
            }

            _backspaceLearningCandidate = null;
            _backspacesSinceAutoSwitch = 0;

            var sep = ch.ToString();
            _lastCommittedWord = word;
            _lastCommittedSeparator = sep;
            _lastCommittedLayout = currentLayout;

            if (IsPaused)
            {
                _pendingSingleChar = null;
                return null;
            }

            // Normalize accidental inverted CapsLock casing (e.g. "gHBDTN" -> "Ghbdtn")
            // BEFORE LanguageDetector so PasswordHeuristic camelCase guards do not block EN->RU recovery.
            string uncapsWord = word;
            bool hasInvertedCaps = capsLockOn &&
                                   Settings.AutoFixCapsLockEnabled &&
                                   CaseAndCapsEngine.TryFixInvertedCapsLock(word, true, Settings, out uncapsWord);
            string wordForDetection = hasInvertedCaps ? uncapsWord : word;

            // 1. Auto-switch & RU->EN Password force-switch
            if (Settings.AutoSwitchEnabled)
            {
                var detection = _detector.Analyze(wordForDetection, currentLayout, Settings, _recentContextLayout, ch);
                if (detection.ShouldSwitch)
                {
                    var convertedSepChar = LayoutMapper.ConvertTrailingSeparator(ch, currentLayout, detection.TargetLayout);
                    var convertedSep = convertedSepChar.ToString();
                    var finalWord = detection.ConvertedWord;
                    bool turnOffCaps = hasInvertedCaps && !detection.IsPasswordForce;

                    string prefixOrig = string.Empty;
                    string prefixRepl = string.Empty;
                    if (!detection.IsPasswordForce)
                        TryConsumePendingSingleChar(currentLayout, detection.TargetLayout, out prefixOrig, out prefixRepl);
                    else
                        _pendingSingleChar = null;

                    // Chain Smart Tricks + Ё-ficator if switched into Russian (and not a password)
                    if (!detection.IsPasswordForce && detection.TargetLayout == KeyboardLayout.Russian)
                    {
                        if (Settings.SmartTricksEnabled)
                        {
                            var trick = _tricksEngine.TryApply(finalWord, KeyboardLayout.Russian, Settings);
                            if (trick.Applied) finalWord = trick.Replacement;
                        }

                        if (Settings.YoFicatorEnabled && _yoFicator.TryFix(finalWord, out var yoWord))
                        {
                            finalWord = yoWord;
                        }
                    }

                    var actionType = detection.IsPasswordForce
                        ? SwitchActionType.PasswordEnForce
                        : SwitchActionType.AutoSwitch;

                    var record = new UndoRecord(
                        word,
                        finalWord,
                        currentLayout,
                        detection.TargetLayout,
                        convertedSep,
                        actionType,
                        DateTime.UtcNow,
                        PrefixOriginal: prefixOrig,
                        PrefixReplaced: prefixRepl);

                    _lastUndo = record;
                    if (actionType == SwitchActionType.AutoSwitch && prefixOrig.Length == 0 && word.Length >= 2)
                        _backspaceLearningCandidate = record;

                    _lastCommittedWord = finalWord;
                    _lastCommittedSeparator = convertedSep;
                    _lastCommittedLayout = detection.TargetLayout;
                    _recentContextLayout = detection.TargetLayout;

                    return new EngineCommand(
                        actionType,
                        BackspaceCount: prefixOrig.Length + word.Length,
                        ReplacementText: prefixRepl + finalWord + convertedSep,
                        FromLayout: currentLayout,
                        ToLayout: detection.TargetLayout,
                        OriginalWord: prefixOrig + word,
                        SwitchSystemLayout: true,
                        SuppressTriggerKey: true,
                        TurnOffCapsLock: turnOffCaps);
                }
            }

            bool becamePendingSingle = ch == ' ' &&
                                       word.Length == 1 &&
                                       IsPendingAmbiguousSingleChar(word[0], currentLayout) &&
                                       !_detector.IsIgnoredOrException(word, Settings);
            _pendingSingleChar = becamePendingSingle
                ? new PendingSingleChar(word, sep, currentLayout, DateTime.UtcNow)
                : null;

            if (!becamePendingSingle && HasAnyLetter(word))
                _recentContextLayout = currentLayout;

            // 1.5 Accidental CapsLock fix in current layout ("пРИВЕТ" -> "Привет" + turn off CapsLock)
            if (capsLockOn && Settings.AutoFixCapsLockEnabled &&
                CaseAndCapsEngine.TryFixInvertedCapsLock(word, true, Settings, out var directCapsFixed))
            {
                var finalWord = directCapsFixed;
                if (Settings.SmartTricksEnabled)
                {
                    var trick = _tricksEngine.TryApply(finalWord, currentLayout, Settings);
                    if (trick.Applied) finalWord = trick.Replacement;
                }

                if (currentLayout == KeyboardLayout.Russian && Settings.YoFicatorEnabled &&
                    _yoFicator.TryFix(finalWord, out var yoAfterCaps))
                {
                    finalWord = yoAfterCaps;
                }

                _lastUndo = new UndoRecord(word, finalWord, currentLayout, currentLayout, sep, SwitchActionType.CapsLockFix, DateTime.UtcNow);
                _lastCommittedWord = finalWord;

                return new EngineCommand(
                    SwitchActionType.CapsLockFix,
                    BackspaceCount: word.Length,
                    ReplacementText: finalWord + sep,
                    FromLayout: currentLayout,
                    ToLayout: currentLayout,
                    OriginalWord: word,
                    SwitchSystemLayout: false,
                    SuppressTriggerKey: true,
                    TurnOffCapsLock: true);
            }

            // 2. Smart Tricks (if enabled)
            if (Settings.SmartTricksEnabled)
            {
                var trick = _tricksEngine.TryApply(word, currentLayout, Settings);
                if (trick.Applied && !string.Equals(trick.Replacement, word, StringComparison.Ordinal))
                {
                    var finalWord = trick.Replacement;
                    if (currentLayout == KeyboardLayout.Russian && Settings.YoFicatorEnabled &&
                        _yoFicator.TryFix(finalWord, out var yoAfterTrick))
                    {
                        finalWord = yoAfterTrick;
                    }

                    _lastUndo = new UndoRecord(word, finalWord, currentLayout, currentLayout, sep, SwitchActionType.SmartTrick, DateTime.UtcNow);
                    _lastCommittedWord = finalWord;

                    return new EngineCommand(
                        SwitchActionType.SmartTrick,
                        BackspaceCount: word.Length,
                        ReplacementText: finalWord + sep,
                        FromLayout: currentLayout,
                        ToLayout: currentLayout,
                        OriginalWord: word,
                        SwitchSystemLayout: false,
                        SuppressTriggerKey: true);
                }
            }

            // 3. Russian Ё-ficator
            if (Settings.YoFicatorEnabled && currentLayout == KeyboardLayout.Russian &&
                _yoFicator.TryFix(word, out var yoFixed))
            {
                _lastUndo = new UndoRecord(word, yoFixed, currentLayout, currentLayout, sep, SwitchActionType.YoFix, DateTime.UtcNow);
                _lastCommittedWord = yoFixed;

                return new EngineCommand(
                    SwitchActionType.YoFix,
                    BackspaceCount: word.Length,
                    ReplacementText: yoFixed + sep,
                    FromLayout: currentLayout,
                    ToLayout: currentLayout,
                    OriginalWord: word,
                    SwitchSystemLayout: false,
                    SuppressTriggerKey: true);
            }

            // 4. Typo correction
            if (Settings.TypoCorrectionEnabled && _typoCorrector.TryCorrect(word, currentLayout, Settings, out var typoFixed))
            {
                _lastUndo = new UndoRecord(word, typoFixed, currentLayout, currentLayout, sep, SwitchActionType.TypoFix, DateTime.UtcNow);
                _lastCommittedWord = typoFixed;

                return new EngineCommand(
                    SwitchActionType.TypoFix,
                    BackspaceCount: word.Length,
                    ReplacementText: typoFixed + sep,
                    FromLayout: currentLayout,
                    ToLayout: currentLayout,
                    OriginalWord: word,
                    SwitchSystemLayout: false,
                    SuppressTriggerKey: true);
            }

            return null;
        }

        if (_currentWord.Length < 64)
        {
            _currentWord.Append(ch);
            if (_currentWord.Length == 1)
                _lastUndo = null;

            if (!IsPaused &&
                Settings.AutoSwitchEnabled &&
                Settings.LiveMidWordSwitchEnabled &&
                !_midWordSwitchedInCurrentToken &&
                _currentWord.Length >= 5)
            {
                var rawPrefix = _currentWord.ToString();
                string prefixForDetection = rawPrefix;
                bool hasInvertedCaps = false;
                if (capsLockOn &&
                    Settings.AutoFixCapsLockEnabled &&
                    CaseAndCapsEngine.TryFixInvertedCapsLock(rawPrefix, true, Settings, out var uncapsPrefix))
                {
                    hasInvertedCaps = true;
                    prefixForDetection = uncapsPrefix;
                }

                var partial = _detector.AnalyzePartial(prefixForDetection, currentLayout, Settings, _recentContextLayout);
                if (partial.ShouldSwitch)
                {
                    TryConsumePendingSingleChar(currentLayout, partial.TargetLayout, out var prefixOrig, out var prefixRepl);

                    var convertedPrefix = partial.ConvertedWord;
                    _currentWord.Clear();
                    _currentWord.Append(convertedPrefix);
                    _midWordSwitchedInCurrentToken = true;
                    _recentContextLayout = partial.TargetLayout;

                    var record = new UndoRecord(
                        rawPrefix,
                        convertedPrefix,
                        currentLayout,
                        partial.TargetLayout,
                        string.Empty,
                        SwitchActionType.AutoSwitch,
                        DateTime.UtcNow,
                        PrefixOriginal: prefixOrig,
                        PrefixReplaced: prefixRepl);

                    _lastUndo = record;
                    _backspaceLearningCandidate = prefixOrig.Length == 0 ? record : null;

                    return new EngineCommand(
                        SwitchActionType.AutoSwitch,
                        BackspaceCount: prefixOrig.Length + (rawPrefix.Length - 1),
                        ReplacementText: prefixRepl + convertedPrefix,
                        FromLayout: currentLayout,
                        ToLayout: partial.TargetLayout,
                        OriginalWord: prefixOrig + rawPrefix,
                        SwitchSystemLayout: true,
                        SuppressTriggerKey: true,
                        TurnOffCapsLock: hasInvertedCaps);
                }
            }
        }
        else
        {
            _currentWord.Clear();
            _midWordSwitchedInCurrentToken = false;
            _pendingSingleChar = null;
        }

        return null;
    }

    /// <summary>
    /// Manual conversion or Undo triggered by DoubleShift or Pause/Break.
    /// NEVER called by Single Shift (Single Shift only switches the system keyboard layout).
    /// </summary>
    public EngineCommand? OnManualConvertOrUndo(KeyboardLayout currentLayout, bool preferUndo = true)
    {
        // Case 1: Undo recent automatic switch/correction (boundary or immediate mid-word switch)
        bool canUndoMidWord = _midWordSwitchedInCurrentToken &&
                              _lastUndo is not null &&
                              string.Equals(_currentWord.ToString(), _lastUndo.ReplacedWord, StringComparison.Ordinal);

        if (preferUndo && _lastUndo is not null &&
            (_currentWord.Length == 0 || canUndoMidWord) &&
            (DateTime.UtcNow - _lastUndo.Timestamp).TotalSeconds <= 15)
        {
            var undo = _lastUndo;
            _lastUndo = null;
            _backspaceLearningCandidate = null;
            _midWordSwitchedInCurrentToken = false;
            _pendingSingleChar = null;

            if (undo.ActionType == SwitchActionType.AutoSwitch &&
                undo.OriginalWord.Length >= 2 &&
                !_dictionaries.IsCoreProtectedWord(undo.OriginalWord))
            {
                _detector.LearnIgnoredWord(undo.OriginalWord);
                OnWordLearned?.Invoke(undo.OriginalWord);
            }

            int bsCount = undo.PrefixReplaced.Length + undo.ReplacedWord.Length + undo.TrailingSeparator.Length;
            string restored = undo.PrefixOriginal + undo.OriginalWord + undo.TrailingSeparator;

            if (canUndoMidWord)
            {
                _currentWord.Clear();
                _currentWord.Append(undo.OriginalWord);
            }
            else
            {
                _lastCommittedWord = undo.OriginalWord;
                _lastCommittedLayout = undo.OriginalLayout;
            }
            _recentContextLayout = undo.OriginalLayout;

            return new EngineCommand(
                SwitchActionType.Undo,
                BackspaceCount: bsCount,
                ReplacementText: restored,
                FromLayout: undo.NewLayout,
                ToLayout: undo.OriginalLayout,
                OriginalWord: undo.PrefixOriginal + undo.ReplacedWord,
                SwitchSystemLayout: undo.NewLayout != undo.OriginalLayout,
                SuppressTriggerKey: false);
        }

        // Case 2: Convert word currently being typed
        if (_currentWord.Length > 0)
        {
            _pendingSingleChar = null;
            var word = _currentWord.ToString();
            var targetLayout = currentLayout == KeyboardLayout.English
                ? KeyboardLayout.Russian
                : KeyboardLayout.English;

            var converted = LayoutMapper.Convert(word, currentLayout, targetLayout);
            _currentWord.Clear();
            _currentWord.Append(converted);
            _recentContextLayout = targetLayout;

            return new EngineCommand(
                SwitchActionType.ManualSwitch,
                BackspaceCount: word.Length,
                ReplacementText: converted,
                FromLayout: currentLayout,
                ToLayout: targetLayout,
                OriginalWord: word,
                SwitchSystemLayout: true,
                SuppressTriggerKey: false);
        }

        // Case 3: Convert last committed word (after space/punctuation)
        if (!string.IsNullOrEmpty(_lastCommittedWord))
        {
            _pendingSingleChar = null;
            var word = _lastCommittedWord;
            var sep = _lastCommittedSeparator;
            var fromLayout = _lastCommittedLayout != KeyboardLayout.Unknown ? _lastCommittedLayout : currentLayout;
            var targetLayout = fromLayout == KeyboardLayout.English
                ? KeyboardLayout.Russian
                : KeyboardLayout.English;

            var converted = LayoutMapper.Convert(word, fromLayout, targetLayout);
            _lastCommittedWord = converted;
            _lastCommittedLayout = targetLayout;
            _recentContextLayout = targetLayout;

            return new EngineCommand(
                SwitchActionType.ManualSwitch,
                BackspaceCount: word.Length + sep.Length,
                ReplacementText: converted + sep,
                FromLayout: fromLayout,
                ToLayout: targetLayout,
                OriginalWord: word,
                SwitchSystemLayout: true,
                SuppressTriggerKey: false);
        }

        return null;
    }

    private void TryConsumePendingSingleChar(
        KeyboardLayout currentLayout,
        KeyboardLayout targetLayout,
        out string prefixOrig,
        out string prefixRepl)
    {
        if (_pendingSingleChar is { } pending &&
            pending.OriginalLayout == currentLayout &&
            (DateTime.UtcNow - pending.Timestamp).TotalSeconds <= 10)
        {
            prefixOrig = pending.OriginalChar + pending.Separator;
            prefixRepl = LayoutMapper.Convert(pending.OriginalChar, pending.OriginalLayout, targetLayout) + pending.Separator;
        }
        else
        {
            prefixOrig = string.Empty;
            prefixRepl = string.Empty;
        }

        _pendingSingleChar = null;
    }

    private static bool IsPendingAmbiguousSingleChar(char ch, KeyboardLayout layout) => layout switch
    {
        KeyboardLayout.English => ch is 'd' or 'D' or 'r' or 'R' or 'c' or 'C' or 'e' or 'E' or 'j' or 'J' or 'f' or 'F',
        KeyboardLayout.Russian => ch is 'ф' or 'Ф' or 'ш' or 'Ш',
        _ => false
    };

    private static bool HasAnyLetter(string token)
    {
        foreach (char c in token)
        {
            if (char.IsLetter(c))
                return true;
        }
        return false;
    }

    private static bool IsWordBoundary(char ch, KeyboardLayout currentLayout)
    {
        if (char.IsWhiteSpace(ch))
            return true;

        // In English layout, ; ' [ ] , . ` can map to Russian letters (ж э х ъ б ю ё),
        // so they stay inside the word token!
        if (currentLayout == KeyboardLayout.English && LayoutMapper.IsEnToRuLetterKey(ch))
            return false;

        return ch is '!' or '?' or ':' or '(' or ')' or '"' or '-' or '/' or '\\' or '\r' or '\n' or '\t'
               || (currentLayout == KeyboardLayout.Russian && ch is '.' or ',' or ';');
    }
}
