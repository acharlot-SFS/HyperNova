using System.Runtime.InteropServices;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Nova.App;

/// <summary>The notification-area icon and its menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _commands;
    private Drawing.Icon? _drawn;

    public TrayIcon(Action open, Action toggleCommands, Action quit)
    {
        _commands = new Forms.ToolStripMenuItem("Command mode", null, (_, _) => toggleCommands());
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(new Forms.ToolStripMenuItem("Open Nova", null, (_, _) => open()));
        menu.Items.Add(_commands);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Quit", null, (_, _) => quit()));

        _icon = new Forms.NotifyIcon
        {
            Text = "Nova",
            ContextMenuStrip = menu,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) open();
        };
    }

    /// <summary>Shows the mode. The icon appears the first time this is called.</summary>
    public void Update(bool commandMode, string voiceColour, string commandColour)
    {
        _commands.Checked = commandMode;
        var next = Draw(Drawing.ColorTranslator.FromHtml(commandMode ? commandColour : voiceColour));
        _icon.Icon = next;
        _icon.Visible = true;
        _drawn?.Dispose();
        _drawn = next;
        _icon.Text = commandMode ? "Nova: command mode" : "Nova: typing mode";
    }

    public void Tip(string title, string text) => _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.None);

    // The logo, flash and ring, in the colour of the current mode.
    private static Drawing.Icon Draw(Drawing.Color colour)
    {
        using var bitmap = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var background = new Drawing.SolidBrush(Drawing.Color.FromArgb(27, 27, 32));
            g.FillEllipse(background, 0, 0, 31, 31);

            // Drawn on the same 48-unit grid as the logo elsewhere.
            g.ScaleTransform(32 / 48f, 32 / 48f);
            using var brush = new Drawing.SolidBrush(colour);
            using var ring = new Drawing.Pen(colour, 4.5f);
            g.DrawEllipse(ring, 9, 9, 30, 30);
            g.FillEllipse(brush, 17, 17, 14, 14);

            using var flare = new Drawing.Drawing2D.GraphicsPath();
            flare.AddBezier(1, 24, 12.3f, 23, 20, 22.7f, 24, 18);
            flare.AddBezier(24, 18, 28, 22.7f, 35.7f, 23, 47, 24);
            flare.AddBezier(47, 24, 35.7f, 25, 28, 25.3f, 24, 30);
            flare.AddBezier(24, 30, 20, 25.3f, 12.3f, 25, 1, 24);
            flare.CloseFigure();
            g.FillPath(brush, flare);
        }

        var handle = bitmap.GetHicon();
        using var borrowed = Drawing.Icon.FromHandle(handle);
        var owned = (Drawing.Icon)borrowed.Clone();
        DestroyIcon(handle);
        return owned;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _drawn?.Dispose();
    }
}
