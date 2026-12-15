using System;
using System.Windows.Media;

namespace Wisper.Models;

/// <summary>
/// The colours a card wears for its app. Values come from the signed off mockup v1.
/// Apps without a theme get the neutral grey card.
/// </summary>
public sealed class AppTheme
{
    public Brush Tile { get; }
    public Brush TileText { get; }
    public Brush Accent { get; }
    public Brush CardBackground { get; }
    public Brush CardLine { get; }
    public Brush Dot => Tile;

    private AppTheme(string tile, string tileText, string accent, string card, string line)
    {
        Tile = Make(tile);
        TileText = Make(tileText);
        Accent = Make(accent);
        CardBackground = Make(card);
        CardLine = Make(line);
    }

    public static readonly AppTheme Discord = new("#5865F2", "#FFFFFF", "#AEB5FF", "#1E2142", "#353A78");
    public static readonly AppTheme Slack = new("#7C3085", "#FFFFFF", "#E9A8F0", "#2C1A30", "#56305C");
    public static readonly AppTheme Outlook = new("#0F6CBD", "#FFFFFF", "#8CC8FF", "#14273A", "#234B70");
    public static readonly AppTheme Steam = new("#2A475E", "#C7E6FA", "#9FD3F5", "#18222C", "#2E4558");
    public static readonly AppTheme Neutral = new("#4A4F5C", "#ECEEF2", "#C9CDD6", "#1E2026", "#33363F");

    public static AppTheme For(string? appName, string? appId)
    {
        var key = ((appName ?? "") + " " + (appId ?? "")).ToLowerInvariant();
        if (key.Contains("discord")) return Discord;
        if (key.Contains("slack")) return Slack;
        if (key.Contains("outlook")) return Outlook;
        if (key.Contains("steam")) return Steam;
        return Neutral;
    }

    private static Brush Make(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
