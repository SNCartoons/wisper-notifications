using System;
using System.Collections.Concurrent;
using System.Windows.Media;

namespace Wisper.Models;

/// <summary>
/// The colours a card wears for its app: tile, tile text, accent (the header line), card background and card line.
/// </summary>
public sealed class AppTheme
{
    private static readonly Color Ground = Color.FromRgb(0x12, 0x13, 0x17);

    public Brush Tile { get; }
    public Brush TileText { get; }
    public Brush Accent { get; }
    public Brush CardBackground { get; }
    public Brush CardLine { get; }
    public Brush Dot => Tile;

    private AppTheme(Color tile, Color tileText, Color accent, Color card, Color line)
    {
        Tile = Make(tile);
        TileText = Make(tileText);
        Accent = Make(accent);
        CardBackground = Make(card);
        CardLine = Make(line);
    }

    private AppTheme(string tile, string tileText, string accent, string card, string line)
        : this(Hex(tile), Hex(tileText), Hex(accent), Hex(card), Hex(line))
    {
    }

    // From the signed off mockup v1.
    public static readonly AppTheme Discord = new("#5865F2", "#FFFFFF", "#AEB5FF", "#1E2142", "#353A78");
    public static readonly AppTheme Slack = new("#7C3085", "#FFFFFF", "#E9A8F0", "#2C1A30", "#56305C");
    public static readonly AppTheme Outlook = new("#0F6CBD", "#FFFFFF", "#8CC8FF", "#14273A", "#234B70");
    public static readonly AppTheme Steam = new("#2A475E", "#C7E6FA", "#9FD3F5", "#18222C", "#2E4558");

    // Round 2: their own tints, made the same way as the others from one base colour.
    public static readonly AppTheme Claude = FromBase(Hex("#D97757"));
    public static readonly AppTheme ChatGpt = FromBase(Hex("#10A37F"));

    /// <summary>A notification that came with no app name and no app ID. A deliberate cool slate, not a missing colour.</summary>
    public static readonly AppTheme Unknown = new("#3E4350", "#ECEEF2", "#AEB4C2", "#191B20", "#30333C");

    /// <summary>Builds a full theme from one colour (an app's brand colour, or the main colour of its icon).</summary>
    public static AppTheme FromBase(Color c)
    {
        ToHsl(c, out var h, out var s, out var l);
        var tile = FromHsl(h, Math.Min(s, 0.75), Math.Clamp(l, 0.40, 0.58));
        var tileText = Luminance(tile) > 0.5 ? Ground : Colors.White;
        var accent = FromHsl(h, Math.Min(s, 0.75), 0.78);
        var card = Mix(Ground, tile, 0.16);
        var line = Mix(Ground, tile, 0.40);
        return new AppTheme(tile, tileText, accent, card, line);
    }

    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static string ToHex(Color c) => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");

    internal static void ToHsl(Color c, out double h, out double s, out double l)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        l = (max + min) / 2;
        if (max - min < 1e-6) { h = 0; s = 0; return; }
        var d = max - min;
        s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
        else if (max == g) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        h *= 60;
    }

    internal static Color FromHsl(double h, double s, double l)
    {
        double C = (1 - Math.Abs(2 * l - 1)) * s;
        double X = C * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = l - C / 2;
        double r, g, b;
        if (h < 60) (r, g, b) = (C, X, 0);
        else if (h < 120) (r, g, b) = (X, C, 0);
        else if (h < 180) (r, g, b) = (0, C, X);
        else if (h < 240) (r, g, b) = (0, X, C);
        else if (h < 300) (r, g, b) = (X, 0, C);
        else (r, g, b) = (C, 0, X);
        return Color.FromRgb(To255(r + m), To255(g + m), To255(b + m));
    }

    private static byte To255(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static Brush Make(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Which theme a notification gets. Fixed themes for a few well known apps; every other app gets the main colour of
/// its icon once Wisper has read it, and until then a steady colour picked from its name (never plain grey).
/// </summary>
public static class AppThemes
{
    private static readonly ConcurrentDictionary<string, AppTheme> FromIcon = new();
    private static readonly ConcurrentDictionary<string, AppTheme> FromName = new();

    public static AppTheme For(string? appName, string? appId)
    {
        if (string.IsNullOrWhiteSpace(appName) && string.IsNullOrWhiteSpace(appId)) return AppTheme.Unknown;
        var fixedTheme = Fixed(appName, appId);
        if (fixedTheme is not null) return fixedTheme;
        var key = Notice.KeyFor(appName, appId);
        if (FromIcon.TryGetValue(key, out var icon)) return icon;
        return FromName.GetOrAdd(key, k => AppTheme.FromBase(NameColour(k)));
    }

    /// <summary>True for apps with a fixed theme, and for notifications with no app at all: no icon to read.</summary>
    public static bool NeedsIcon(string? appName, string? appId, string key) =>
        !(string.IsNullOrWhiteSpace(appName) && string.IsNullOrWhiteSpace(appId))
        && Fixed(appName, appId) is null
        && !FromIcon.ContainsKey(key);

    public static void SetIconColour(string key, System.Windows.Media.Color colour) =>
        FromIcon[key] = AppTheme.FromBase(colour);

    private static AppTheme? Fixed(string? appName, string? appId)
    {
        var k = ((appName ?? "") + " " + (appId ?? "")).ToLowerInvariant();
        if (k.Contains("discord")) return AppTheme.Discord;
        if (k.Contains("slack")) return AppTheme.Slack;
        if (k.Contains("outlook")) return AppTheme.Outlook;
        if (k.Contains("steam")) return AppTheme.Steam;
        if (k.Contains("chatgpt") || k.Contains("openai")) return AppTheme.ChatGpt;
        if (k.Contains("claude")) return AppTheme.Claude;
        return null;
    }

    /// <summary>A steady hue from the app's key, so an app keeps the same colour until its icon is read.</summary>
    private static System.Windows.Media.Color NameColour(string key)
    {
        uint hash = 2166136261;
        foreach (var ch in key) { hash ^= ch; hash *= 16777619; }
        return AppTheme.FromHsl(hash % 360, 0.55, 0.5);
    }
}
