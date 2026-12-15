using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Wisper.Infrastructure;

namespace Wisper.Models;

public enum NoticeState
{
    New,
    Read,
    Archived,
}

/// <summary>
/// One popup notification as Wisper saved it. Shaped for several PCs from day one:
/// a global id, and the PC it was caught on.
/// </summary>
public sealed partial class Notice : ObservableObject
{
    private NoticeState _state;
    private bool _pinned;
    private bool _isSelected;

    public required string Id { get; init; }
    public required string Pc { get; init; }
    public uint WindowsId { get; init; }
    public string? AppName { get; init; }
    public string? AppId { get; init; }
    public DateTimeOffset? Created { get; init; }
    public required DateTimeOffset Caught { get; init; }
    public required IReadOnlyList<string> Lines { get; init; }
    public bool WasAlreadyThere { get; init; }
    public string? Problems { get; init; }
    public DateTimeOffset? StateChanged { get; set; }

    public NoticeState State
    {
        get => _state;
        set
        {
            if (Set(ref _state, value))
            {
                Raise(nameof(StateLabel));
                Raise(nameof(ArchiveLabel));
                Raise(nameof(IsRead));
                Raise(nameof(DetailRows));
            }
        }
    }

    public bool Pinned
    {
        get => _pinned;
        set
        {
            if (Set(ref _pinned, value))
            {
                Raise(nameof(PinLabel));
                Raise(nameof(StateLabel));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public DateTimeOffset When => Created ?? Caught;

    public AppTheme Theme => AppThemes.For(AppName, AppId);

    public string AppLabel => string.IsNullOrWhiteSpace(AppName) ? "Unknown app" : AppName!;

    /// <summary>Filter and mute key: one per app. Notifications with no app info share one key.</summary>
    public string AppKey => KeyFor(AppName, AppId);

    public static string KeyFor(string? appName, string? appId) =>
        (appId ?? appName ?? "").Trim().ToLowerInvariant() is { Length: > 0 } k ? k : "unknown";

    /// <summary>Same app, same title, same text: these collapse into one card.</summary>
    public string RepeatKey => AppKey + "\u0001" + Title + "\u0001" + Body;

    public string Mono
    {
        get
        {
            var name = AppLabel == "Unknown app" ? "?" : AppLabel;
            var first = name.FirstOrDefault(char.IsLetterOrDigit);
            return first == default ? "?" : char.ToUpperInvariant(first).ToString();
        }
    }

    public string Title => Lines.Count > 0 ? Lines[0] : "(no text)";

    public string Body => Lines.Count > 1 ? string.Join("\n", Lines.Skip(1)) : "";

    public bool IsRead => State == NoticeState.Read;

    public string TimeLabel => FormatShort(When.ToLocalTime());

    public string HeaderLine => AppLabel + " · " + TimeLabel;

    /// <summary>Long form of when it arrived, for the list of times on a repeated card.</summary>
    public string WhenLong => FormatLong(When.ToLocalTime());

    public string PinLabel => Pinned ? "Saved for later" : "Save for later";

    public string ArchiveLabel => State == NoticeState.Archived ? "Move back to Read" : "Archive";

    public string StateLabel => StateName(State) + (Pinned ? ", saved for later" : "");

    public IReadOnlyList<KeyValuePair<string, string>> DetailRows
    {
        get
        {
            var rows = new List<KeyValuePair<string, string>>();
            var discord = DiscordTitle().Match(Title);
            if (ReferenceEquals(Theme, AppTheme.Discord) && discord.Success)
            {
                rows.Add(new("From", discord.Groups["who"].Value));
                rows.Add(new("Channel", discord.Groups["channel"].Value));
                rows.Add(new("Server", discord.Groups["server"].Value));
            }
            rows.Add(new("Received", Created is { } c ? FormatLong(c.ToLocalTime()) : "unknown"));
            rows.Add(new("Caught by Wisper", FormatLong(Caught.ToLocalTime())));
            rows.Add(new("App", AppLabel));
            rows.Add(new("App ID", string.IsNullOrWhiteSpace(AppId) ? "unknown" : AppId!));
            rows.Add(new("Windows ID", WindowsId.ToString(CultureInfo.InvariantCulture)));
            rows.Add(new("Status", StateName(State)));
            if (WasAlreadyThere) rows.Add(new("Note", "Was already in the Windows notification center when Wisper started"));
            if (!string.IsNullOrWhiteSpace(Problems)) rows.Add(new("Problems", Problems!));
            return rows;
        }
    }

    public static string StateName(NoticeState s) => s switch
    {
        NoticeState.New => "New",
        NoticeState.Read => "Read",
        _ => "Archived",
    };

    /// <summary>Removes the invisible direction marks some apps (Discord) wrap names in.</summary>
    public static string Clean(string text) =>
        InvisibleMarks().Replace(text, "").Trim();

    private static string FormatShort(DateTimeOffset t)
    {
        var today = DateTime.Today;
        var day = t.Date;
        var clock = t.ToString("h:mm tt", CultureInfo.CurrentCulture);
        if (day == today) return clock;
        if (day == today.AddDays(-1)) return "Yesterday " + clock;
        if (day > today.AddDays(-7)) return t.ToString("ddd ", CultureInfo.CurrentCulture) + clock;
        return t.ToString("MMM d", CultureInfo.CurrentCulture);
    }

    private static string FormatLong(DateTimeOffset t) =>
        t.ToString("ddd, MMM d yyyy, h:mm:ss tt", CultureInfo.CurrentCulture);

    [GeneratedRegex("[⁦⁧⁨⁩‎‏‪-‮]")]
    private static partial Regex InvisibleMarks();

    // Discord server posts: "Sender (#channel, Server)".
    [GeneratedRegex(@"^(?<who>.+?) \((?<channel>#[^,]+), (?<server>.+)\)$")]
    private static partial Regex DiscordTitle();
}
