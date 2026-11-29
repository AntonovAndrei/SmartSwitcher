using System.Drawing;
using System.Globalization;

namespace SmartSwitcher.App.Theme;

public sealed record PaletteTokens(
    string SoftWash,
    string SoftWashAlt,
    string CreamSurface,
    string PureCard,
    string PlateBg,
    string PillTint,
    string TintBorder,
    string SubtleDivider,
    string HoverBg,
    string Text,
    string Muted,
    string Primary,
    string PrimaryText,
    string Secondary,
    string SecondaryText,
    string SoftOk,
    string OffTrack,
    string RuColor,
    string EnColor
);

public sealed record AppPalette(
    string Id,
    string Name,
    string ShortName,
    string Subtitle,
    IReadOnlyList<string> Swatches,
    PaletteTokens Light,
    PaletteTokens Dark
);

/// <summary>
/// 8 curated soft-minimalist Claude Atelier palettes (Marigold Silk + 7 user palettes),
/// pairing calm background washes with genuine complementary accent colors across UI switches,
/// buttons, titlebar icon, tray badges, Caret Badge, and layered notifications.
/// </summary>
public static class PaletteCatalog
{
    public static IReadOnlyList<AppPalette> All { get; } =
    [
        new(
            Id: "marigold",
            Name: "Marigold Silk",
            ShortName: "Marigold",
            Subtitle: "Янтарный шёлк и спокойный флот",
            Swatches: ["#2E4365", "#E59D2C", "#F3D58D", "#EBDDC5"],
            Light: new(
                SoftWash: "#F5EAD1", SoftWashAlt: "#FAF2DF", CreamSurface: "#FBF9F4", PureCard: "#FCFBF8",
                PlateBg: "rgba(46, 67, 101, 0.065)", PillTint: "rgba(46, 67, 101, 0.12)",
                TintBorder: "rgba(180, 140, 72, 0.28)", SubtleDivider: "rgba(180, 140, 72, 0.18)",
                HoverBg: "rgba(229, 157, 44, 0.09)", Text: "#222834", Muted: "#6E6D68",
                Primary: "#2E4365", PrimaryText: "#FFFFFF", Secondary: "#D48D22", SecondaryText: "#FFFFFF",
                SoftOk: "#6EAE62", OffTrack: "#E0D6C2", RuColor: "#D48D22", EnColor: "#2E4365"),
            Dark: new(
                SoftWash: "#1D222D", SoftWashAlt: "#222836", CreamSurface: "#171B24", PureCard: "#161A23",
                PlateBg: "rgba(229, 157, 44, 0.085)", PillTint: "rgba(229, 157, 44, 0.16)",
                TintBorder: "rgba(229, 157, 44, 0.24)", SubtleDivider: "rgba(229, 157, 44, 0.15)",
                HoverBg: "rgba(229, 157, 44, 0.09)", Text: "#F2EFE9", Muted: "#9D9B95",
                Primary: "#E59D2C", PrimaryText: "#1A1409", Secondary: "#7B98C4", SecondaryText: "#0F1724",
                SoftOk: "#7BB870", OffTrack: "#2D323E", RuColor: "#E59D2C", EnColor: "#6F90BF")
        ),
        new(
            Id: "emerald",
            Name: "Emerald Mist",
            ShortName: "Emerald",
            Subtitle: "Мята и небесный баланс",
            Swatches: ["#2F7B9A", "#2F9B76", "#CBE8DC", "#F4F9F6"],
            Light: new(
                SoftWash: "#E6F3ED", SoftWashAlt: "#EEF7F3", CreamSurface: "#F8FBF9", PureCard: "#FCFEFD",
                PlateBg: "rgba(47, 123, 154, 0.07)", PillTint: "rgba(47, 155, 118, 0.14)",
                TintBorder: "rgba(47, 155, 118, 0.25)", SubtleDivider: "rgba(47, 155, 118, 0.16)",
                HoverBg: "rgba(47, 155, 118, 0.075)", Text: "#16241E", Muted: "#61746C",
                Primary: "#2F7B9A", PrimaryText: "#FFFFFF", Secondary: "#2F9B76", SecondaryText: "#FFFFFF",
                SoftOk: "#3BA37D", OffTrack: "#D0E0D8", RuColor: "#2F9B76", EnColor: "#2F7B9A"),
            Dark: new(
                SoftWash: "#192622", SoftWashAlt: "#1E2D27", CreamSurface: "#171E1C", PureCard: "#161C1A",
                PlateBg: "rgba(100, 181, 214, 0.08)", PillTint: "rgba(100, 181, 214, 0.16)",
                TintBorder: "rgba(92, 194, 158, 0.24)", SubtleDivider: "rgba(92, 194, 158, 0.15)",
                HoverBg: "rgba(92, 194, 158, 0.08)", Text: "#EAF4F0", Muted: "#8DA59B",
                Primary: "#64B5D6", PrimaryText: "#091B24", Secondary: "#58BE99", SecondaryText: "#0A2118",
                SoftOk: "#58BE99", OffTrack: "#283631", RuColor: "#58BE99", EnColor: "#64B5D6")
        ),
        new(
            Id: "seaglass",
            Name: "Sea Glass Pastel",
            ShortName: "Sea Glass",
            Subtitle: "Аква, тёплый коралл и лаванда",
            Swatches: ["#E07848", "#3B97A1", "#C1A4D4", "#EAA1A9"],
            Light: new(
                SoftWash: "#E6F3F4", SoftWashAlt: "#F0F7F7", CreamSurface: "#F8FBFA", PureCard: "#FCFDFD",
                PlateBg: "rgba(224, 120, 72, 0.075)", PillTint: "rgba(75, 168, 178, 0.14)",
                TintBorder: "rgba(75, 168, 178, 0.26)", SubtleDivider: "rgba(75, 168, 178, 0.17)",
                HoverBg: "rgba(75, 168, 178, 0.08)", Text: "#1C2C30", Muted: "#64767A",
                Primary: "#E07848", PrimaryText: "#FFFFFF", Secondary: "#3B97A1", SecondaryText: "#FFFFFF",
                SoftOk: "#5EA88A", OffTrack: "#D0DFE2", RuColor: "#E07848", EnColor: "#3B97A1"),
            Dark: new(
                SoftWash: "#19282D", SoftWashAlt: "#1E3036", CreamSurface: "#172024", PureCard: "#161F22",
                PlateBg: "rgba(238, 141, 96, 0.085)", PillTint: "rgba(238, 141, 96, 0.16)",
                TintBorder: "rgba(98, 189, 198, 0.24)", SubtleDivider: "rgba(98, 189, 198, 0.15)",
                HoverBg: "rgba(98, 189, 198, 0.09)", Text: "#ECF5F6", Muted: "#91AAAE",
                Primary: "#EE8D60", PrimaryText: "#261108", Secondary: "#62BDC6", SecondaryText: "#0A2022",
                SoftOk: "#8BB88D", OffTrack: "#2A3A3E", RuColor: "#EE8D60", EnColor: "#62BDC6")
        ),
        new(
            Id: "riviera",
            Name: "Riviera Peach",
            ShortName: "Riviera",
            Subtitle: "Тёплый персик и индиго",
            Swatches: ["#2D4A94", "#DF7A2E", "#FFE1C6", "#6B8F5E"],
            Light: new(
                SoftWash: "#FCECD9", SoftWashAlt: "#FDF3E7", CreamSurface: "#FCF9F5", PureCard: "#FFFDFB",
                PlateBg: "rgba(45, 74, 148, 0.065)", PillTint: "rgba(235, 132, 52, 0.14)",
                TintBorder: "rgba(220, 128, 56, 0.26)", SubtleDivider: "rgba(200, 130, 72, 0.17)",
                HoverBg: "rgba(235, 132, 52, 0.075)", Text: "#212B4A", Muted: "#6E7284",
                Primary: "#2D4A94", PrimaryText: "#FFFFFF", Secondary: "#DF7A2E", SecondaryText: "#FFFFFF",
                SoftOk: "#6B8F5E", OffTrack: "#E3D4C4", RuColor: "#DF7A2E", EnColor: "#2D4A94"),
            Dark: new(
                SoftWash: "#1E2336", SoftWashAlt: "#23293E", CreamSurface: "#171C2C", PureCard: "#161B2A",
                PlateBg: "rgba(235, 142, 71, 0.085)", PillTint: "rgba(235, 142, 71, 0.16)",
                TintBorder: "rgba(125, 167, 220, 0.22)", SubtleDivider: "rgba(125, 167, 220, 0.15)",
                HoverBg: "rgba(235, 142, 71, 0.09)", Text: "#F5F0EB", Muted: "#A1A9C2",
                Primary: "#EB8E47", PrimaryText: "#241204", Secondary: "#7DA7DC", SecondaryText: "#0E1C33",
                SoftOk: "#87AE78", OffTrack: "#2B3249", RuColor: "#EB8E47", EnColor: "#7DA7DC")
        ),
        new(
            Id: "botanical",
            Name: "Botanical Honey",
            ShortName: "Botanical",
            Subtitle: "Лесной лист и мягкий мёд",
            Swatches: ["#3D6E4A", "#C9931D", "#F4EBD1", "#5A4033"],
            Light: new(
                SoftWash: "#F4EBD1", SoftWashAlt: "#F8F2DF", CreamSurface: "#FAF8F1", PureCard: "#FDFCF8",
                PlateBg: "rgba(61, 110, 74, 0.075)", PillTint: "rgba(201, 147, 29, 0.16)",
                TintBorder: "rgba(61, 110, 74, 0.24)", SubtleDivider: "rgba(166, 134, 62, 0.17)",
                HoverBg: "rgba(61, 110, 74, 0.075)", Text: "#2E231D", Muted: "#6E6359",
                Primary: "#3D6E4A", PrimaryText: "#FFFFFF", Secondary: "#C9931D", SecondaryText: "#FFFFFF",
                SoftOk: "#3D6E4A", OffTrack: "#DDD5C0", RuColor: "#3D6E4A", EnColor: "#C9931D"),
            Dark: new(
                SoftWash: "#231F1A", SoftWashAlt: "#29241E", CreamSurface: "#1C1916", PureCard: "#1B1815",
                PlateBg: "rgba(235, 184, 61, 0.085)", PillTint: "rgba(235, 184, 61, 0.16)",
                TintBorder: "rgba(235, 184, 61, 0.22)", SubtleDivider: "rgba(235, 184, 61, 0.15)",
                HoverBg: "rgba(235, 184, 61, 0.085)", Text: "#F2EDE2", Muted: "#A89D91",
                Primary: "#EBB83D", PrimaryText: "#211805", Secondary: "#7BB387", SecondaryText: "#0E1F12",
                SoftOk: "#7BB387", OffTrack: "#312C26", RuColor: "#75AD81", EnColor: "#EBB83D")
        ),
        new(
            Id: "amethyst",
            Name: "Lavender Citrus",
            ShortName: "Lavender",
            Subtitle: "Сиреневая пудра и нежная олива",
            Swatches: ["#6C8736", "#7454A0", "#B8A1CF", "#DEC454"],
            Light: new(
                SoftWash: "#EFE9F7", SoftWashAlt: "#F5F0FA", CreamSurface: "#FAF8FC", PureCard: "#FDFCFE",
                PlateBg: "rgba(108, 135, 54, 0.08)", PillTint: "rgba(116, 84, 160, 0.14)",
                TintBorder: "rgba(116, 84, 160, 0.24)", SubtleDivider: "rgba(116, 84, 160, 0.16)",
                HoverBg: "rgba(116, 84, 160, 0.075)", Text: "#281E38", Muted: "#6E6480",
                Primary: "#6C8736", PrimaryText: "#FFFFFF", Secondary: "#7454A0", SecondaryText: "#FFFFFF",
                SoftOk: "#6C8736", OffTrack: "#DBD3E6", RuColor: "#7454A0", EnColor: "#6C8736"),
            Dark: new(
                SoftWash: "#231C2F", SoftWashAlt: "#282035", CreamSurface: "#1C1725", PureCard: "#1B1623",
                PlateBg: "rgba(222, 196, 84, 0.085)", PillTint: "rgba(178, 150, 212, 0.16)",
                TintBorder: "rgba(178, 150, 212, 0.24)", SubtleDivider: "rgba(178, 150, 212, 0.15)",
                HoverBg: "rgba(178, 150, 212, 0.09)", Text: "#F2EEF7", Muted: "#A89BBD",
                Primary: "#DEC454", PrimaryText: "#211C07", Secondary: "#B296D4", SecondaryText: "#191026",
                SoftOk: "#96AE5D", OffTrack: "#302840", RuColor: "#B296D4", EnColor: "#DEC454")
        ),
        new(
            Id: "ember",
            Name: "Cobalt & Apricot",
            ShortName: "Cobalt",
            Subtitle: "Чистое небо, кобальт и абрикос",
            Swatches: ["#DE6A2C", "#2C74B8", "#6BB8EE", "#D9EAF7"],
            Light: new(
                SoftWash: "#E6EFF9", SoftWashAlt: "#EEF4FC", CreamSurface: "#F8FAFD", PureCard: "#FCFDFF",
                PlateBg: "rgba(222, 106, 44, 0.075)", PillTint: "rgba(44, 116, 184, 0.14)",
                TintBorder: "rgba(44, 116, 184, 0.24)", SubtleDivider: "rgba(44, 116, 184, 0.16)",
                HoverBg: "rgba(44, 116, 184, 0.075)", Text: "#162438", Muted: "#5D6E85",
                Primary: "#DE6A2C", PrimaryText: "#FFFFFF", Secondary: "#2C74B8", SecondaryText: "#FFFFFF",
                SoftOk: "#3E87C9", OffTrack: "#CDDAE9", RuColor: "#DE6A2C", EnColor: "#2C74B8"),
            Dark: new(
                SoftWash: "#172336", SoftWashAlt: "#1C2A40", CreamSurface: "#141C2B", PureCard: "#131B29",
                PlateBg: "rgba(238, 129, 72, 0.085)", PillTint: "rgba(99, 176, 235, 0.16)",
                TintBorder: "rgba(99, 176, 235, 0.24)", SubtleDivider: "rgba(99, 176, 235, 0.15)",
                HoverBg: "rgba(99, 176, 235, 0.09)", Text: "#EDF3FA", Muted: "#90A6C4",
                Primary: "#EE8148", PrimaryText: "#260E03", Secondary: "#63B0EB", SecondaryText: "#0A1A2B",
                SoftOk: "#63B0EB", OffTrack: "#24334B", RuColor: "#EE8148", EnColor: "#63B0EB")
        ),
        new(
            Id: "bauhaus",
            Name: "Warm Studio",
            ShortName: "Studio",
            Subtitle: "Тёплый дуб, охра и шифер",
            Swatches: ["#2F4668", "#C8921F", "#F1E9D6", "#537D4B"],
            Light: new(
                SoftWash: "#F1E9D6", SoftWashAlt: "#F5EFE0", CreamSurface: "#F8F5EE", PureCard: "#FBF9F4",
                PlateBg: "rgba(47, 70, 104, 0.07)", PillTint: "rgba(200, 146, 31, 0.17)",
                TintBorder: "rgba(47, 70, 104, 0.22)", SubtleDivider: "rgba(47, 70, 104, 0.16)",
                HoverBg: "rgba(47, 70, 104, 0.065)", Text: "#212D40", Muted: "#666B75",
                Primary: "#2F4668", PrimaryText: "#FFFFFF", Secondary: "#C8921F", SecondaryText: "#FFFFFF",
                SoftOk: "#537D4B", OffTrack: "#D8D1C2", RuColor: "#C8921F", EnColor: "#2F4668"),
            Dark: new(
                SoftWash: "#1E2534", SoftWashAlt: "#232C3D", CreamSurface: "#191F2C", PureCard: "#181E2A",
                PlateBg: "rgba(224, 173, 63, 0.085)", PillTint: "rgba(224, 173, 63, 0.16)",
                TintBorder: "rgba(224, 173, 63, 0.22)", SubtleDivider: "rgba(224, 173, 63, 0.15)",
                HoverBg: "rgba(224, 173, 63, 0.085)", Text: "#F2EFE8", Muted: "#9FA7B5",
                Primary: "#E0AD3F", PrimaryText: "#1A1407", Secondary: "#7898C4", SecondaryText: "#0F1724",
                SoftOk: "#7BA871", OffTrack: "#2B3445", RuColor: "#E0AD3F", EnColor: "#6F8FBF")
        )
    ];

    public static AppPalette GetPalette(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            foreach (var p in All)
            {
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
        }
        return All[0];
    }

    public static PaletteTokens GetTokens(string? id, bool darkMode)
    {
        var p = GetPalette(id);
        return darkMode ? p.Dark : p.Light;
    }

    public static Color ParseHex(string hex) => ColorTranslator.FromHtml(hex);

    public static Color ParseCssColor(string value, Color? fallback = null)
    {
        var def = fallback ?? Color.FromArgb(40, 128, 128, 128);
        if (string.IsNullOrWhiteSpace(value)) return def;

        var trimmed = value.Trim();
        if (trimmed.StartsWith('#'))
        {
            try { return ColorTranslator.FromHtml(trimmed); }
            catch { return def; }
        }

        bool isRgba = trimmed.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase);
        bool isRgb = !isRgba && trimmed.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase);
        if ((isRgba || isRgb) && trimmed.EndsWith(')'))
        {
            var inner = trimmed[(isRgba ? 5 : 4)..^1];
            var parts = inner.Split(',');
            if (parts.Length >= 3 &&
                int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) &&
                int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int g) &&
                int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int b))
            {
                int a = 255;
                if (isRgba && parts.Length >= 4 &&
                    double.TryParse(parts[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double af))
                {
                    a = Math.Clamp((int)Math.Round(af * 255.0), 0, 255);
                }

                return Color.FromArgb(a, Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
            }
        }

        return def;
    }

    public static string BuildCssVariables(string? paletteId, bool darkMode)
    {
        var t = GetTokens(paletteId, darkMode);
        return string.Join("; ",
            $"--ss-soft-wash: {t.SoftWash}",
            $"--ss-soft-wash-alt: {t.SoftWashAlt}",
            $"--ss-cream: {t.CreamSurface}",
            $"--ss-pure: {t.PureCard}",
            $"--ss-plate: {t.PlateBg}",
            $"--ss-pill: {t.PillTint}",
            $"--ss-tint-border: {t.TintBorder}",
            $"--ss-divider: {t.SubtleDivider}",
            $"--ss-hover: {t.HoverBg}",
            $"--ss-text: {t.Text}",
            $"--ss-muted: {t.Muted}",
            $"--ss-primary: {t.Primary}",
            $"--ss-primary-text: {t.PrimaryText}",
            $"--ss-secondary: {t.Secondary}",
            $"--ss-secondary-text: {t.SecondaryText}",
            $"--ss-ok: {t.SoftOk}",
            $"--ss-off-track: {t.OffTrack}",
            $"--ss-ru: {t.RuColor}",
            $"--ss-en: {t.EnColor}",
            $"color-scheme: {(darkMode ? "dark" : "light")}"
        ) + ";";
    }
}
