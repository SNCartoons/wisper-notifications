using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wisper.Data;
using Wisper.Infrastructure;
using Wisper.Models;

namespace Wisper.ViewModels;

public enum ChipKind
{
    All,
    App,
    Muted,
}

public sealed class FilterChip
{
    private static readonly Brush OnBack = Frozen("#ECEEF2");
    private static readonly Brush OffBack = Frozen("#1B1D23");
    private static readonly Brush OnText = Frozen("#121317");
    private static readonly Brush OffText = Frozen("#ECEEF2");
    private static readonly Brush OffLine = Frozen("#2A2D36");
    private static readonly Brush OnCount = Frozen("#3C404B");
    private static readonly Brush OffCount = Frozen("#B4B9C6");
    public static readonly Brush AllDot = Frozen("#8FE3C8");
    public static readonly Brush MutedDot = Frozen("#5B6170");

    public required ChipKind Kind { get; init; }
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required Brush Dot { get; init; }
    public int Count { get; init; }
    public bool IsOn { get; init; }

    public string CountText => Kind == ChipKind.Muted ? Count.ToString() : Count + " new";
    public Brush Back => IsOn ? OnBack : OffBack;
    public Brush Text => IsOn ? OnText : OffText;
    public Brush Line => IsOn ? OnBack : OffLine;
    public Brush CountBrush => IsOn ? OnCount : OffCount;

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

public sealed record MutedApp(string Key, string Label);

public sealed class MainViewModel : ObservableObject
{
    /// <summary>The Archive column shows the newest this many cards; older ones stay saved.</summary>
    private const int ArchiveShown = 300;
    private const string MutedSetting = "muted_apps";
    private static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(8);

    private readonly NoticeStore _store;
    private readonly List<Notice> _all = new();
    private readonly Dictionary<string, string> _muted = new();
    private readonly DispatcherTimer _undoTimer;
    private List<Notice> _undoBuffer = new();
    private string _filter = "all";
    private NoticeCard? _selected;
    private string? _selectedNoticeId;
    private bool _accessProblem;
    private int _newTotal;
    private int _newCount, _readCount, _archiveCount;
    private string _undoText = "";
    private bool _undoVisible;
    private bool _isLoading = true;

    public MainViewModel(NoticeStore store)
    {
        _store = store;
        _undoTimer = new DispatcherTimer { Interval = UndoTime };
        _undoTimer.Tick += (_, _) => EndUndo();

        OpenCommand = new RelayCommand(p => { if (p is NoticeCard c) Open(c); });
        PinCommand = new RelayCommand(p => { if (p is NoticeCard c) TogglePin(c); });
        ArchiveCommand = new RelayCommand(p => { if (p is NoticeCard c) ToggleArchive(c); });
        DeleteCommand = new RelayCommand(p => { if (p is NoticeCard c) Delete(c.Members, c.Count == 1 ? "Deleted" : "Deleted " + c.Count); });
        ClearReadCommand = new RelayCommand(_ => ClearRead());
        MuteCommand = new RelayCommand(p => { if (p is NoticeCard c) Mute(c.AppKey, c.AppLabel); });
        UndoCommand = new RelayCommand(_ => Undo());
        MarkAllReadCommand = new RelayCommand(_ => MarkAllRead());
        CloseDetailCommand = new RelayCommand(_ => Select(null));
        OpenSettingsCommand = new RelayCommand(_ => OpenNotificationSettings());
        RetryAccessCommand = new RelayCommand(_ => RetryAccess?.Invoke());
    }

    public ObservableCollection<NoticeCard> NewItems { get; } = new();
    public ObservableCollection<NoticeCard> ReadItems { get; } = new();
    public ObservableCollection<NoticeCard> ArchiveItems { get; } = new();
    public ObservableCollection<FilterChip> Chips { get; } = new();
    public ObservableCollection<MutedApp> MutedApps { get; } = new();

    public ICommand OpenCommand { get; }
    public ICommand PinCommand { get; }
    public ICommand ArchiveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand ClearReadCommand { get; }
    public ICommand MuteCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand MarkAllReadCommand { get; }
    public ICommand CloseDetailCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand RetryAccessCommand { get; }

    /// <summary>Set by the app: asks Windows for access again.</summary>
    public Action? RetryAccess { get; set; }

    /// <summary>Notification counts per column (a card with ×10 counts 10).</summary>
    public int NewCount { get => _newCount; private set => Set(ref _newCount, value); }
    public int ReadCount { get => _readCount; private set => Set(ref _readCount, value); }
    public int ArchiveCount { get => _archiveCount; private set => Set(ref _archiveCount, value); }

    /// <summary>All new notifications from apps that are not muted, whatever the filter. Shown on the tray icon.</summary>
    public int NewTotal { get => _newTotal; private set => Set(ref _newTotal, value); }

    public NoticeCard? Selected
    {
        get => _selected;
        private set
        {
            if (_selected is not null) _selected.IsSelected = false;
            if (Set(ref _selected, value)) Raise(nameof(HasSelection));
            if (_selected is not null) _selected.IsSelected = true;
        }
    }

    public bool HasSelection => _selected is not null;

    public bool AccessProblem { get => _accessProblem; set => Set(ref _accessProblem, value); }

    public string UndoText { get => _undoText; private set => Set(ref _undoText, value); }
    public bool UndoVisible { get => _undoVisible; private set => Set(ref _undoVisible, value); }

    /// <summary>True until the saved notifications have been read; empty-column messages wait for it.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (!Set(ref _isLoading, value)) return;
            Raise(nameof(NewEmpty));
            Raise(nameof(ReadEmpty));
            Raise(nameof(ArchiveEmpty));
        }
    }

    public bool NewEmpty => !_isLoading && _newCount == 0;
    public bool ReadEmpty => !_isLoading && _readCount == 0;
    public bool ArchiveEmpty => !_isLoading && _archiveCount == 0;

    /// <summary>Everything Wisper needs from its file to fill the window. Safe to read off the window's thread.</summary>
    public sealed record Saved(List<Notice> Notices, Dictionary<string, string> Colours, string? MutedJson);

    public static Saved ReadSaved(NoticeStore store) =>
        new(store.LoadAll(), store.LoadAppColours(), store.GetSetting(MutedSetting));

    /// <summary>Reads and shows the saved notifications in one go (demo mode).</summary>
    public void Load() => Apply(ReadSaved(_store));

    /// <summary>Shows what <see cref="ReadSaved"/> read. Call on the window's thread.</summary>
    public void Apply(Saved saved)
    {
        _all.Clear();
        _all.AddRange(saved.Notices);
        foreach (var (key, hex) in saved.Colours)
        {
            try { AppThemes.SetIconColour(key, AppTheme.Hex(hex)); }
            catch (Exception ex) { Log.Error("load app colour", ex); }
        }
        LoadMuted(saved.MutedJson);
        IsLoading = false;
        Refresh();
    }

    public void Add(Notice n)
    {
        _all.Add(n);
        Refresh();
    }

    /// <summary>An app's icon colour was read: remember it and repaint.</summary>
    public void SetAppColour(string appKey, Color colour)
    {
        AppThemes.SetIconColour(appKey, colour);
        try { _store.SaveAppColour(appKey, AppTheme.ToHex(colour)); }
        catch (Exception ex) { Log.Error("save app colour", ex); }
        Refresh();
    }

    // ----- Filter and mute -----

    public void PickFilter(string key)
    {
        _filter = key;
        Refresh();
    }

    public void Mute(string key, string label)
    {
        _muted[key] = label;
        SaveMuted();
        if (_filter == key) _filter = "all";
        if (_selected is not null && _selected.Latest.AppKey == key) Select(null);
        Refresh();
    }

    public void Unmute(string key)
    {
        if (_muted.Remove(key)) SaveMuted();
        Refresh();
    }

    private void LoadMuted(string? json)
    {
        _muted.Clear();
        try
        {
            if (json is not null)
                foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new())
                    _muted[k] = v;
        }
        catch (Exception ex)
        {
            Log.Error("load muted apps", ex);
        }
    }

    private void SaveMuted()
    {
        try { _store.SetSetting(MutedSetting, JsonSerializer.Serialize(_muted)); }
        catch (Exception ex) { Log.Error("save muted apps", ex); }
    }

    // ----- Card actions -----

    /// <summary>Opens the card holding this notification (used by demo mode for its screenshot).</summary>
    public void OpenById(string noticeId)
    {
        var card = NewItems.Concat(ReadItems).Concat(ArchiveItems).FirstOrDefault(c => c.Contains(noticeId));
        if (card is not null) Open(card);
    }

    private void Open(NoticeCard card)
    {
        foreach (var n in card.Members.Where(n => n.State == NoticeState.New)) ChangeState(n, NoticeState.Read);
        _selectedNoticeId = card.Latest.Id;
        Refresh();
    }

    private void Select(NoticeCard? card)
    {
        _selectedNoticeId = card?.Latest.Id;
        Selected = card;
    }

    private void TogglePin(NoticeCard card)
    {
        var pin = !card.Pinned;
        foreach (var n in card.Members)
        {
            n.Pinned = pin;
            n.StateChanged = DateTimeOffset.Now;
            Save(n);
        }
        Refresh();
    }

    private void ToggleArchive(NoticeCard card)
    {
        var to = card.State == NoticeState.Archived ? NoticeState.Read : NoticeState.Archived;
        foreach (var n in card.Members) ChangeState(n, to);
        Refresh();
    }

    private void MarkAllRead()
    {
        foreach (var n in _all.Where(n => n.State == NoticeState.New && Shown(n)).ToList())
            ChangeState(n, NoticeState.Read);
        Refresh();
    }

    private void ClearRead()
    {
        var gone = _all.Where(n => n.State == NoticeState.Read && Shown(n)).ToList();
        if (gone.Count == 0) return;
        Delete(gone, "Cleared " + gone.Count + " from Read");
    }

    /// <summary>Removes notifications for good, with a short Undo.</summary>
    private void Delete(IReadOnlyList<Notice> notices, string message)
    {
        try { _store.Delete(notices.ToList()); }
        catch (Exception ex) { Log.Error("delete", ex); return; }

        var ids = notices.Select(n => n.Id).ToHashSet();
        _all.RemoveAll(n => ids.Contains(n.Id));
        if (_selectedNoticeId is not null && ids.Contains(_selectedNoticeId)) _selectedNoticeId = null;

        _undoBuffer = notices.ToList();
        UndoText = message;
        UndoVisible = true;
        _undoTimer.Stop();
        _undoTimer.Start();
        Refresh();
    }

    private void Undo()
    {
        if (_undoBuffer.Count == 0) return;
        try { _store.Restore(_undoBuffer); }
        catch (Exception ex) { Log.Error("undo delete", ex); }
        _all.AddRange(_undoBuffer);
        EndUndo();
        Refresh();
    }

    private void EndUndo()
    {
        _undoTimer.Stop();
        _undoBuffer = new List<Notice>();
        UndoVisible = false;
    }

    private void ChangeState(Notice n, NoticeState state)
    {
        n.State = state;
        n.StateChanged = DateTimeOffset.Now;
        Save(n);
    }

    private void Save(Notice n)
    {
        try { _store.SaveState(n); }
        catch (Exception ex) { Log.Error("save state", ex); }
    }

    // ----- Building the columns -----

    private bool Visible(Notice n) => !_muted.ContainsKey(n.AppKey);

    private bool Shown(Notice n) => Visible(n) && (_filter == "all" || n.AppKey == _filter);

    private void Refresh()
    {
        var shown = _all.Where(Shown).ToList();
        var newCards = Cards(shown, NoticeState.New);
        var readCards = Cards(shown, NoticeState.Read);
        var archiveCards = Cards(shown, NoticeState.Archived).Take(ArchiveShown).ToList();

        Fill(NewItems, newCards);
        Fill(ReadItems, readCards);
        Fill(ArchiveItems, archiveCards);

        NewCount = shown.Count(n => n.State == NoticeState.New);
        ReadCount = shown.Count(n => n.State == NoticeState.Read);
        ArchiveCount = shown.Count(n => n.State == NoticeState.Archived);
        Raise(nameof(NewEmpty));
        Raise(nameof(ReadEmpty));
        Raise(nameof(ArchiveEmpty));

        // Selection follows the notification it was on (a card can move columns or gain repeats).
        var sel = _selectedNoticeId is null
            ? null
            : newCards.Concat(readCards).Concat(archiveCards).FirstOrDefault(c => c.Contains(_selectedNoticeId));
        Selected = sel;
        if (sel is null) _selectedNoticeId = null;

        BuildChips();

        MutedApps.Clear();
        foreach (var (k, label) in _muted.OrderBy(m => m.Value)) MutedApps.Add(new MutedApp(k, label));

        NewTotal = _all.Count(n => n.State == NoticeState.New && Visible(n));
    }

    /// <summary>Cards for one column, newest first; identical repeats collapse into one.</summary>
    private static List<NoticeCard> Cards(IEnumerable<Notice> notices, NoticeState state) =>
        notices.Where(n => n.State == state)
            .GroupBy(n => n.RepeatKey)
            .Select(g => new NoticeCard(g.ToList()))
            .OrderByDescending(c => c.Latest.When)
            .ToList();

    private void BuildChips()
    {
        var visible = _all.Where(Visible).ToList();
        var groups = visible.GroupBy(n => n.AppKey)
            .Select(g => new { g.Key, First = g.OrderByDescending(n => n.When).First(), New = g.Count(n => n.State == NoticeState.New), Total = g.Count() })
            .OrderByDescending(g => g.New).ThenByDescending(g => g.Total).ThenBy(g => g.First.AppLabel)
            .ToList();
        if (_filter != "all" && groups.All(g => g.Key != _filter)) _filter = "all";

        Chips.Clear();
        Chips.Add(new FilterChip
        {
            Kind = ChipKind.All, Key = "all", Label = "All", Dot = FilterChip.AllDot, IsOn = _filter == "all",
            Count = visible.Count(n => n.State == NoticeState.New),
        });
        foreach (var g in groups)
        {
            Chips.Add(new FilterChip
            {
                Kind = ChipKind.App, Key = g.Key, Label = g.First.AppLabel, Dot = g.First.Theme.Dot,
                IsOn = _filter == g.Key, Count = g.New,
            });
        }
        if (_muted.Count > 0)
        {
            Chips.Add(new FilterChip
            {
                Kind = ChipKind.Muted, Key = "muted", Label = "Muted", Dot = FilterChip.MutedDot, Count = _muted.Count,
            });
        }
    }

    private static void Fill(ObservableCollection<NoticeCard> target, IEnumerable<NoticeCard> items)
    {
        target.Clear();
        foreach (var c in items) target.Add(c);
    }

    private static void OpenNotificationSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error("open notification settings", ex); }
    }
}
