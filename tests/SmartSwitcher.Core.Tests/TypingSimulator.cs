using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Layout;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Tests;

public sealed class DictionaryFixture
{
    public DictionaryProvider Dictionaries { get; } = new();
}

internal static class TypingSimulator
{
    public static (string Text, KeyboardLayout FinalLayout, bool CapsOn, List<EngineCommand> Commands) TypeDetailed(
        SwitcherEngine engine,
        string input,
        KeyboardLayout startLayout,
        bool initialCapsOn = false,
        bool autoSwitchSystemLayout = true)
    {
        var buffer = new List<char>();
        var commands = new List<EngineCommand>();
        var layout = startLayout;
        bool capsOn = initialCapsOn;

        foreach (char rawChar in input)
        {
            char physicalChar = rawChar;
            if (initialCapsOn && !capsOn && char.IsLetter(physicalChar))
            {
                // Hardware CapsLock is now OFF, so unshifted keys typed in input-Caps-ON become lowercase
                physicalChar = char.IsUpper(physicalChar) ? char.ToLowerInvariant(physicalChar) : char.ToUpperInvariant(physicalChar);
            }

            char typedChar = autoSwitchSystemLayout && layout != startLayout
                ? LayoutMapper.Convert(physicalChar.ToString(), startLayout, layout)[0]
                : physicalChar;

            var cmd = engine.OnCharacterTyped(typedChar, layout, isExcludedContext: false, capsLockOn: capsOn);
            if (cmd is not null)
            {
                commands.Add(cmd);
                if (!cmd.SuppressTriggerKey)
                    buffer.Add(typedChar);

                int remove = Math.Min(cmd.BackspaceCount, buffer.Count);
                buffer.RemoveRange(buffer.Count - remove, remove);

                if (cmd.SwitchSystemLayout && autoSwitchSystemLayout)
                    layout = cmd.ToLayout;

                if (cmd.TurnOffCapsLock)
                    capsOn = false;

                buffer.AddRange(cmd.ReplacementText);
            }
            else
            {
                buffer.Add(typedChar);
            }
        }

        return (new string(buffer.ToArray()), layout, capsOn, commands);
    }

    public static string Type(
        SwitcherEngine engine,
        string input,
        KeyboardLayout startLayout,
        bool autoSwitchSystemLayout = true) =>
        TypeDetailed(engine, input, startLayout, initialCapsOn: false, autoSwitchSystemLayout).Text;
}
