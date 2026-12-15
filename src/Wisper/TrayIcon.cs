using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Wisper.Infrastructure;
using Wisper.ViewModels;

namespace Wisper;

/// <summary>
/// The icon by the clock. Left click opens Wisper. Right click: the version, Open, Muted apps (with Unmute),
/// Start with Windows, Quit. Closing the window only hides it; Quit is the one way to stop Wisper.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _startup;
    private readonly ToolStripMenuItem _muted;
    private readonly Func<IReadOnlyList<MutedApp>> _mutedApps;
    private readonly Action<string> _unmute;

    public TrayIcon(System.Drawing.Icon icon, string version, Action open, Action quit,
        Func<IReadOnlyList<MutedApp>> mutedApps, Action<string> unmute)
    {
        _mutedApps = mutedApps;
        _unmute = unmute;

        _startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartWithWindows.IsOn };
        _startup.CheckedChanged += (_, _) => StartWithWindows.Set(_startup.Checked);
        _muted = new ToolStripMenuItem("Muted apps");

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Wisper " + version) { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        var openItem = new ToolStripMenuItem("Open Wisper", null, (_, _) => open());
        openItem.Font = new System.Drawing.Font(openItem.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add(openItem);
        menu.Items.Add(_muted);
        menu.Items.Add(_startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Quit Wisper", null, (_, _) => quit()));
        menu.Opening += (_, _) =>
        {
            _startup.Checked = StartWithWindows.IsOn;
            FillMuted();
        };

        _icon = new NotifyIcon
        {
            Icon = icon,
            Text = "Wisper",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) open(); };
    }

    private void FillMuted()
    {
        _muted.DropDownItems.Clear();
        var apps = _mutedApps();
        _muted.Text = apps.Count == 0 ? "Muted apps (none)" : "Muted apps (" + apps.Count + ")";
        _muted.Enabled = apps.Count > 0;
        foreach (var app in apps)
        {
            var key = app.Key;
            _muted.DropDownItems.Add(new ToolStripMenuItem("Unmute " + app.Label, null, (_, _) => _unmute(key)));
        }
    }

    public void SetNewCount(int count) =>
        _icon.Text = count == 0 ? "Wisper: all caught up" : "Wisper: " + count + " new";

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
