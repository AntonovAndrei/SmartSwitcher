using System.IO;
using System.Media;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Win32;

/// <summary>
/// Generates pleasant, crisp in-memory WAV audio cues with 3 selectable presets
/// (SoftClick, Typewriter, Drop) matching SmartSwitcher.
/// </summary>
public sealed class SoundService
{
    private readonly Dictionary<(SoundPreset, int), byte[]> _cache = new();

    public SoundService()
    {
        // Pre-synthesize cue variants: 0 = switch, 1 = fix/trick, 2 = undo, 3 = pause
        foreach (SoundPreset preset in Enum.GetValues<SoundPreset>())
        {
            _cache[(preset, 0)] = BuildCue(preset, 0);
            _cache[(preset, 1)] = BuildCue(preset, 1);
            _cache[(preset, 2)] = BuildCue(preset, 2);
            _cache[(preset, 3)] = BuildCue(preset, 3);
        }
    }

    public void Play(SwitchActionType actionType, bool enabled, SoundPreset preset = SoundPreset.SoftClick)
    {
        if (!enabled) return;

        int slot = actionType switch
        {
            SwitchActionType.AutoSwitch or SwitchActionType.ManualSwitch or SwitchActionType.SelectionConvert or SwitchActionType.PasswordEnForce => 0,
            SwitchActionType.TypoFix or SwitchActionType.YoFix or SwitchActionType.SmartTrick
                or SwitchActionType.CapsLockFix or SwitchActionType.CaseConvert => 1,
            SwitchActionType.Undo => 2,
            SwitchActionType.PauseToggled => 3,
            _ => 0
        };

        if (!_cache.TryGetValue((preset, slot), out var wav))
            return;

        Task.Run(() =>
        {
            try
            {
                using var ms = new MemoryStream(wav, writable: false);
                using var player = new SoundPlayer(ms);
                player.Play();
            }
            catch
            {
                // Ignore if audio device unavailable
            }
        });
    }

    private static byte[] BuildCue(SoundPreset preset, int slot) =>
        (preset, slot) switch
        {
            (SoundPreset.SoftClick, 0) => SynthesizeTone(540, 760, 48, 0.13),
            (SoundPreset.SoftClick, 1) => SynthesizeTone(720, 880, 40, 0.10),
            (SoundPreset.SoftClick, 2) => SynthesizeTone(640, 410, 58, 0.13),
            (SoundPreset.SoftClick, 3) => SynthesizeTone(420, 420, 70, 0.11),

            (SoundPreset.Typewriter, 0) => SynthesizeClick(1400, 30, 0.16),
            (SoundPreset.Typewriter, 1) => SynthesizeClick(1850, 26, 0.13),
            (SoundPreset.Typewriter, 2) => SynthesizeClick(980, 42, 0.15),
            (SoundPreset.Typewriter, 3) => SynthesizeClick(760, 52, 0.13),

            (SoundPreset.Drop, 0) => SynthesizeTone(480, 960, 62, 0.13),
            (SoundPreset.Drop, 1) => SynthesizeTone(660, 1080, 52, 0.10),
            (SoundPreset.Drop, 2) => SynthesizeTone(860, 460, 68, 0.13),
            (SoundPreset.Drop, 3) => SynthesizeTone(520, 520, 72, 0.11),

            _ => SynthesizeTone(560, 760, 48, 0.12)
        };

    private static byte[] SynthesizeTone(double freqStart, double freqEnd, int durationMs, double volume)
    {
        const int sampleRate = 22050;
        int samples = sampleRate * durationMs / 1000;
        int dataSize = samples * 2;

        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);
        WriteWavHeader(bw, sampleRate, dataSize);

        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / samples;
            double env = Math.Sin(Math.PI * t);
            double freq = freqStart + (freqEnd - freqStart) * t;
            phase += 2.0 * Math.PI * freq / sampleRate;
            short sample = (short)(Math.Sin(phase) * env * volume * short.MaxValue);
            bw.Write(sample);
        }

        return ms.ToArray();
    }

    private static byte[] SynthesizeClick(double centerFreq, int durationMs, double volume)
    {
        const int sampleRate = 22050;
        int samples = sampleRate * durationMs / 1000;
        int dataSize = samples * 2;

        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);
        WriteWavHeader(bw, sampleRate, dataSize);

        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / samples;
            double env = Math.Exp(-8.0 * t) * Math.Sin(Math.PI * t);
            phase += 2.0 * Math.PI * centerFreq / sampleRate;
            short sample = (short)((0.7 * Math.Sin(phase) + 0.3 * Math.Sin(phase * 2.1)) * env * volume * short.MaxValue);
            bw.Write(sample);
        }

        return ms.ToArray();
    }

    private static void WriteWavHeader(BinaryWriter bw, int sampleRate, int dataSize)
    {
        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataSize);
    }
}
