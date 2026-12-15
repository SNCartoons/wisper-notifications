using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using Wisper.Data;
using Wisper.Infrastructure;
using Wisper.Models;

namespace Wisper.ViewModels;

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

    public required string Key { get; init; }
    public required string Label { get; init; }
    public required Brush Dot { get; init; }
    public int NewCount { get; init; }
    public bool IsOn { get; init; }

    public string CountText => NewCount + " new";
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

public sealed class MainViewModel : ObservableObject
{
    /// <summary>The Archive column shows the newest this many; older ones stay saved.</summary>
    private const int ArchiveShown = 300;

    private readonly NoticeStore _store;
    private readonly List<Notice> _all = new();
    private string _filter = "all";
    private Notice? _selected;
    private bool _accessProblem;
    private int _newTotal;

    public MainViewModel(NoticeStore store, string pc)
    {
        _store = store;
        PcLabel = "This PC only: " + pc;

        OpenCommand = new RelayCommand(p => { if (p is Notice n) Open(n); });
        PinCommand = new RelayCommand(p => { if (p is Notice n) TogglePin(n); });
        ArchiveCommand = new RelayCommand(p => { if (p is Notice n) ToggleArchive(n); });
        MarkAllReadCommand = new RelayCommand(_ => MarkAllRead());
        FilterCommand = new RelayCommand(p => { if (p is string key) { _filter = key; Refresh(); } });
        CloseDetailCommand = new RelayCommand(_ => Selected = null);
        OpenSettingsCommand = new RelayCommand(_ => OpenNotificationSettings());
        RetryAccessCommand = new RelayCommand(_ => RetryAccess?.Invoke());
    }

    public ObservableCollection<Notice> NewItems { get; } = new();
    public ObservableCollection<Notice> ReadItems { get; } = new();
    public ObservableCollection<Notice> ArchiveItems { get; } = new();
    public ObservableCollection<FilterChip> Chips { get; } = new();

    public ICommand OpenCommand { get; }
    public ICommand PinCommand { get; }
    public ICommand ArchiveCommand { get; }
    public ICommand MarkAllReadCommand { get; }
    public ICommand FilterCommand { get; }
    public ICommand CloseDetailCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand RetryAccessCommand { get; }

    /// <summary>Set by the app: asks Windows for access again.</summary>
    public Action? RetryAccess { get; set; }

    public string PcLabel { get; }

    public int NewCount => NewItems.Count;
    public int ReadCount => ReadItems.Count;
    public int ArchiveCount => _all.Count(n => n.State == NoticeState.Archived && Matches(n));

    /// <summary>All new notifications, whatever the filter. Shown on the tray icon.</summary>
    public int NewTotal
    {
        get => _newTotal;
        private set => Set(ref _newTotal, value);
    }

    public Notice? Selected
    {
        get => _selected;
        set
        {
            if (_selected is not null) _selected.IsSelected = false;
            if (Set(ref _selected, value)) Raise(nameof(HasSelection));
            if (_selected is not null) _selected.IsSelected = true;
        }
    }

    public bool HasSelection => _selected is not null;

    public bool AccessProblem
    {
        get => _accessProblem;
        set => Set(ref _accessProblem, value);
    }

    public void Load()
    {
        _all.Clear();
        _all.AddRange(_store.LoadAll());
        Refresh();
    }

    public void Add(Notice n)
    {
        _all.Add(n);
        Refresh();
    }

    private void Open(Notice n)
    {
        if (n.State == NoticeState.New) ChangeState(n, NoticeState.Read);
        Selected = n;
        Refresh();
    }

    private void TogglePin(Notice n)
    {
        n.Pinned = !n.Pinned;
        n.StateChanged = DateTimeOffset.Now;
        Save(n);
    }

    private void ToggleArchive(Notice n)
    {
        ChangeState(n, n.State == NoticeState.Archived ? NoticeState.Read : NoticeState.Archived);
        Refresh();
    }

    private void MarkAllRead()
    {
        foreach (var n in _all.Where(n => n.State == NoticeState.New && Matches(n)).ToList())
            ChangeState(n, NoticeState.Read);
        Refresh();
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

    private bool Matches(Notice n) => _filter == "all" || n.AppKey == _filter;

    private void Refresh()
    {
        var shown = _all.Where(Matches).OrderByDescending(n => n.When).ToList();
        Fill(NewItems, shown.Where(n => n.State == NoticeState.New));
        Fill(ReadItems, shown.Where(n => n.State == NoticeState.Read));
        Fill(ArchiveItems, shown.Where(n => n.State == NoticeState.Archived).Take(ArchiveShown));

        // Chips: All, then every app seen, busiest first.
        var groups = _all.GroupBy(n => n.AppKey)
            .Select(g => new { g.Key, First = g.First(), New = g.Count(n => n.State == NoticeState.New), Total = g.Count() })
            .OrderByDescending(g => g.New).ThenByDescending(g => g.Total).ThenBy(g => g.First.AppLabel)
            .ToList();
        if (_filter != "all" && groups.All(g => g.Key != _filter)) _filter = "all";

        Chips.Clear();
        Chips.Add(new FilterChip
        {
            Key = "all", Label = "All", Dot = FilterChip.AllDot, IsOn = _filter == "all",
            NewCount = _all.Count(n => n.State == NoticeState.New),
        });
        foreach (var g in groups)
        {
            Chips.Add(new FilterChip
            {
                Key = g.Key, Label = g.First.AppLabel, Dot = g.First.Theme.Dot, IsOn = _filter == g.Key, NewCount = g.New,
            });
        }

        NewTotal = _all.Count(n => n.State == NoticeState.New);
        Raise(nameof(NewCount));
        Raise(nameof(ReadCount));
        Raise(nameof(ArchiveCount));
    }

    private static void Fill(ObservableCollection<Notice> target, IEnumerable<Notice> items)
    {
        target.Clear();
        foreach (var n in items) target.Add(n);
    }

    private static void OpenNotificationSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error("open notification settings", ex); }
    }
}
