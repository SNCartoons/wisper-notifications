using System;
using System.Windows.Forms;
using Wisper.Infrastructure;

namespace Wisper;

/// <summary>
/// The icon by the clock. Double click opens Wisper. Right click: Open, Start with Windows, Quit.
/// Closing the window only hides it; Quit is the one way to stop Wisper.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _startup;

    public TrayIcon(System.Drawing.Icon icon, Action open, Action quit)
    {
        _startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartWithWindows.IsOn };
        _startup.CheckedChanged += (_, _) => StartWithWindows.Set(_startup.Checked);

        var menu = new ContextMenuStrip();
        var openItem = new ToolStripMenuItem("Open Wisper", null, (_, _) => open());
        openItem.Font = new System.Drawing.Font(openItem.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add(openItem);
        menu.Items.Add(_startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Quit Wisper", null, (_, _) => quit()));
        menu.Opening += (_, _) => _startup.Checked = StartWithWindows.IsOn;

        _icon = new NotifyIcon
        {
            Icon = icon,
            Text = "Wisper",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) open(); };
    }

    public void SetNewCount(int count) =>
        _icon.Text = count == 0 ? "Wisper: all caught up" : "Wisper: " + count + " new";

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
