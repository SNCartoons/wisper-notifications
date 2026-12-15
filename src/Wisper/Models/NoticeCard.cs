using System.Collections.Generic;
using System.Linq;
using Wisper.Infrastructure;

namespace Wisper.Models;

/// <summary>
/// One card in a column. Usually one notification; identical repeats from the same app (same title and text)
/// in the same column share one card with a count, showing the latest time.
/// </summary>
public sealed class NoticeCard : ObservableObject
{
    private bool _isSelected;

    public NoticeCard(IReadOnlyList<Notice> members)
    {
        Members = members.OrderByDescending(n => n.When).ToList();
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Notice> Members { get; }

    public Notice Latest => Members[0];

    public int Count => Members.Count;
    public bool HasRepeats => Count > 1;
    public string CountLabel => "×" + Count;

    public AppTheme Theme => Latest.Theme;
    public string Mono => Latest.Mono;
    public string AppLabel => Latest.AppLabel;
    public string Title => Latest.Title;
    public string Body => Latest.Body;
    public string HeaderLine => Latest.HeaderLine;
    public NoticeState State => Latest.State;
    public bool IsRead => State == NoticeState.Read;

    /// <summary>Trash shows on Read and Archive cards, not New ones.</summary>
    public bool CanDelete => State != NoticeState.New;

    public bool Pinned => Members.Any(n => n.Pinned);
    public string PinLabel => Pinned ? "Saved for later" : "Save for later";
    public string ArchiveLabel => Latest.ArchiveLabel;
    public string DeleteLabel => Count > 1 ? "Delete all " + Count : "Delete";
    public string AppKey => Latest.AppKey;
    public string MuteLabel => "Mute " + AppLabel;

    public string StateLabel =>
        Notice.StateName(State) + (Pinned ? ", saved for later" : "") + (HasRepeats ? ", " + Count + " times" : "");

    public IReadOnlyList<KeyValuePair<string, string>> DetailRows => Latest.DetailRows;

    /// <summary>Each time this popup arrived, newest first. Shown on a repeated card.</summary>
    public IReadOnlyList<string> Times => Members.Select(n => n.WhenLong).ToList();

    public string TimesHeading => "Each time (" + Count + ")";

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public bool Contains(string noticeId) => Members.Any(n => n.Id == noticeId);
}
