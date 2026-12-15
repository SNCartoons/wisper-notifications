using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Wisper.ViewModels;

namespace Wisper;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        SourceInitialized += (_, _) => UseDarkTitleBar();
    }

    /// <summary>The X hides Wisper to the tray. It keeps catching notifications until Quit.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (System.Windows.Application.Current is App { IsQuitting: false })
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    /// <summary>Left click: filter by that app. The Muted chip opens the list of muted apps instead.</summary>
    private void Chip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FilterChip chip } element) return;
        if (chip.Kind == ChipKind.Muted)
            ShowMenu(element, MutedMenu());
        else
            _vm.PickFilter(chip.Key);
    }

    /// <summary>Right click an app chip: Mute. Right click the Muted chip: the muted list.</summary>
    private void Chip_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: FilterChip chip } element) return;

        if (chip.Kind == ChipKind.App)
        {
            var menu = new ContextMenu();
            var mute = new MenuItem { Header = "Mute " + chip.Label };
            mute.Click += (_, _) => _vm.Mute(chip.Key, chip.Label);
            menu.Items.Add(mute);
            menu.Items.Add(new MenuItem { Header = "Hides its notifications until you unmute it", IsEnabled = false, FontSize = 12 });
            ShowMenu(element, menu);
        }
        else if (chip.Kind == ChipKind.Muted)
        {
            ShowMenu(element, MutedMenu());
        }
    }

    private ContextMenu MutedMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "Muted apps", IsEnabled = false, FontSize = 12 });
        foreach (var app in _vm.MutedApps)
        {
            var item = new MenuItem { Header = "Unmute " + app.Label };
            item.Click += (_, _) => _vm.Unmute(app.Key);
            menu.Items.Add(item);
        }
        return menu;
    }

    private static void ShowMenu(FrameworkElement target, ContextMenu menu)
    {
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void UseDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int on = 1;
            DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        }
        catch
        {
            // Older Windows: keep the default title bar.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
