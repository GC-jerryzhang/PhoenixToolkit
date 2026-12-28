using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PhoenixToolkit.Models;

namespace PhoenixToolkit;

internal enum Tone { Text, Muted, Accent, Success, Warning }
internal enum ButtonStyle { Normal, Primary, Soft, Plain }
internal enum Surface { Card, Banner, Input }

internal sealed record Palette(Color Canvas, Color Card, Color Text, Color Muted, Color Border, Color Field,
    Color Tint, Color Accent, Color Primary, Color Success, Color Warning)
{
    private static Color Hex(string value) => ColorTranslator.FromHtml("#" + value);
    internal static readonly Palette Light = new(Hex("F2F5FA"), Color.White, Hex("172338"), Hex("596B84"),
        Hex("D5DFEC"), Hex("F8FAFD"), Hex("E6EEFF"), Hex("2B56D3"), Hex("2C56D7"), Hex("087854"), Hex("92540A"));
    internal static readonly Palette Dark = new(Hex("111827"), Hex("1D2738"), Hex("EBF0FF"), Hex("ABBDD7"),
        Hex("40506B"), Hex("141E2E"), Hex("26395E"), Hex("A0BCFF"), Hex("375EDD"), Hex("6AE6BC"), Hex("FFCA75"));

    internal static Palette Resolve(ThemePreference preference)
    {
        if (SystemInformation.HighContrast)
            return new(SystemColors.Window, SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText,
                SystemColors.WindowText, SystemColors.Window, SystemColors.Window, SystemColors.HotTrack,
                SystemColors.Highlight, SystemColors.WindowText, SystemColors.WindowText);
        if (preference == ThemePreference.System)
        {
            try
            {
                if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                        "AppsUseLightTheme", 1) is 0) return Dark;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        }
        return preference == ThemePreference.Dark ? Dark : Light;
    }

    internal Color Ink(Tone tone) => tone switch
    {
        Tone.Muted => Muted, Tone.Accent => Accent, Tone.Success => Success, Tone.Warning => Warning, _ => Text
    };
}

internal static class Ui
{
    internal static readonly Font Body = new("Microsoft YaHei UI", 9F);
    internal static readonly Font Heading = new("Microsoft YaHei UI", 10.5F, FontStyle.Bold);
    internal static readonly Font Title = new("Microsoft YaHei UI", 12F, FontStyle.Bold);
    internal static readonly Font Icons = new("Segoe MDL2 Assets", 11F);
    internal static readonly Icon? Logo = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

    internal static Label Label(string text, Tone tone = Tone.Text, Font? font = null) => new()
    {
        Text = text, Tag = tone, AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty,
        Font = font ?? Body, UseMnemonic = false
    };

    internal static TableLayoutPanel Grid(int rows, params float[] columns)
    {
        var grid = new TableLayoutPanel
        {
            RowCount = rows, ColumnCount = columns.Length, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top, Margin = Padding.Empty, Padding = Padding.Empty
        };
        foreach (var width in columns)
            grid.ColumnStyles.Add(width == 0 ? new ColumnStyle(SizeType.AutoSize) : new ColumnStyle(SizeType.Percent, width));
        for (var i = 0; i < rows; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return grid;
    }

    internal static FlowLayoutPanel HeadingRow(string glyph, string text)
    {
        var line = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left,
            WrapContents = false, Margin = Padding.Empty
        };
        var icon = Label(glyph, Tone.Accent, Icons);
        icon.AccessibleRole = AccessibleRole.None;
        icon.Margin = new Padding(0, 0, 7, 0);
        line.Controls.Add(icon);
        line.Controls.Add(Label(text, font: Heading));
        return line;
    }

    internal static FlowLayoutPanel Actions(params Button[] buttons)
    {
        var line = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right, WrapContents = false, Margin = new Padding(0, 18, 0, 0)
        };
        foreach (var button in buttons)
        {
            if (line.Controls.Count > 0) button.Margin = new Padding(0, 0, 8, 0);
            line.Controls.Add(button);
        }
        return line;
    }

    internal static void Dialog(Form form, string title, Control layout, ThemePreference preference)
    {
        form.SuspendLayout();
        form.Text = title;
        form.Font = Body;
        form.FormBorderStyle = FormBorderStyle.FixedDialog;
        form.MinimizeBox = form.MaximizeBox = form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.CenterParent;
        form.AutoSize = true;
        form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        layout.Dock = DockStyle.Fill;
        layout.Padding = new Padding(22);
        form.Controls.Add(layout);
        form.ResumeLayout(true);
        Apply(form, preference);
    }

    internal static void Apply(Form form, ThemePreference preference)
    {
        var p = Palette.Resolve(preference);
        form.BackColor = form is MainForm ? p.Canvas : p.Card;
        form.ForeColor = p.Text;
        PaintChildren(form, p);
        form.HandleCreated -= ApplyTitleBar;
        form.HandleCreated += ApplyTitleBar;
        if (form.IsHandleCreated) ApplyTitleBar(form, EventArgs.Empty);
        form.Invalidate(true);
    }

    private static void PaintChildren(Control parent, Palette p)
    {
        foreach (Control child in parent.Controls)
        {
            child.ForeColor = p.Ink(child.Tag is Tone tone ? tone : Tone.Text);
            switch (child)
            {
                case WaveAccent:
                    child.ForeColor = p.Accent;
                    break;
                case RoundPanel panel:
                    panel.Palette = p;
                    panel.BackColor = panel.Kind switch { Surface.Banner => p.Tint, Surface.Input => p.Field, _ => p.Card };
                    break;
                case ActionButton button:
                    button.Palette = p;
                    button.BackColor = parent.BackColor;
                    break;
                case TextBoxBase or NumericUpDown or ComboBox:
                    child.BackColor = p.Field;
                    continue;
            }
            PaintChildren(child, p);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

    private static void ApplyTitleBar(object? sender, EventArgs e)
    {
        if (sender is not Form form || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) return;
        int dark = form.BackColor == Palette.Dark.Card || form.BackColor == Palette.Dark.Canvas ? 1 : 0;
        DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
    }

    internal static void FillRound(Graphics g, Size size, int radius, Color fill, Color border)
    {
        var w = size.Width - 1;
        var h = size.Height - 1;
        var d = Math.Min(2 * radius, Math.Min(w, h));
        if (d <= 0) return;
        using var path = new GraphicsPath();
        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(w - d, 0, d, d, 270, 90);
        path.AddArc(w - d, h - d, d, d, 0, 90);
        path.AddArc(0, h - d, d, d, 90, 90);
        path.CloseFigure();
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(border);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
    }
}

internal sealed class MenuRenderer(Palette colors) : ToolStripProfessionalRenderer(new MenuColors(colors))
{
    private sealed class MenuColors(Palette p) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => p.Card;
        public override Color MenuItemSelected => p.Tint;
        public override Color MenuItemBorder => p.Tint;
        public override Color MenuBorder => p.Border;
        public override Color ImageMarginGradientBegin => p.Card;
        public override Color ImageMarginGradientMiddle => p.Card;
        public override Color ImageMarginGradientEnd => p.Card;
    }
}

internal sealed class WaveAccent : Control
{
    internal WaveAccent()
    {
        Dock = DockStyle.Fill;
        Margin = new Padding(12, 0, 12, 0);
        TabStop = false;
        Size = Size.Empty;
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 100 || SystemInformation.HighContrast) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(36, ForeColor));
        for (int i = 0; i < 10; i++)
            e.Graphics.DrawBezier(pen, 0, Height * (.72f + i * .03f), Width * .36f, Height * (1.04f - i * .1f),
                Width * .62f, Height * (-.68f + i * .14f), Width, Height * (.76f - i * .055f));
    }
}

internal sealed class RoundPanel : Panel
{
    internal Surface Kind { get; }
    internal Palette Palette { get; set; } = Palette.Light;

    internal RoundPanel(Surface kind = Surface.Card)
    {
        Kind = kind;
        DoubleBuffered = ResizeRedraw = AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = Padding.Empty;
        Padding = kind == Surface.Input ? new Padding(9, 6, 9, 6) : new Padding(18, 14, 18, 14);
        Enter += (_, _) => Invalidate();
        Leave += (_, _) => Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        var input = Kind == Surface.Input;
        var edge = input && ContainsFocus ? Palette.Accent : Kind == Surface.Banner ? BackColor : Palette.Border;
        Ui.FillRound(e.Graphics, ClientSize, input ? 6 : 11, BackColor, edge);
    }
}

internal sealed class ActionButton : Button
{
    internal const string Folder = "folder";
    private readonly string glyph;
    private readonly ButtonStyle style;
    private bool hover, pressed;
    internal Palette Palette { get; set; } = Palette.Light;

    internal ActionButton(string text, string glyph = "", ButtonStyle style = ButtonStyle.Normal)
    {
        this.glyph = glyph;
        this.style = style;
        Text = text;
        Font = Ui.Body;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Margin = Padding.Empty;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Anchor = AnchorStyles.Left;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
    }

    private void DrawFolder(Graphics g, int x, Color color)
    {
        var state = g.Save();
        g.TranslateTransform(x, (Height - IconWidth) / 2f);
        g.ScaleTransform(IconWidth / 24f, IconWidth / 24f);
        using var pen = new Pen(color, 1.65f) { LineJoin = LineJoin.Round };
        g.DrawPolygon(pen, new Point[] { new(2, 5), new(10, 5), new(13, 8), new(21, 8), new(21, 19), new(2, 19) });
        g.DrawLine(pen, 2, 10, 21, 10);
        g.Restore(state);
    }

    private int IconWidth => string.IsNullOrEmpty(glyph) ? 0 : Ui.Icons.Height + 2;
    private int Gap => IconWidth == 0 || Text.Length == 0 ? 0 : 6;
    private Size Caption => TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = Caption;
        return new Size(Math.Max(MinimumSize.Width, text.Width + IconWidth + Gap + 26),
            Math.Max(MinimumSize.Height, Math.Max(Font.Height, IconWidth) + 14));
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); pressed = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Palette;
        var primary = style == ButtonStyle.Primary;
        var fill = style switch
        {
            ButtonStyle.Primary => p.Primary, ButtonStyle.Soft => p.Tint, ButtonStyle.Normal => p.Card, _ => BackColor
        };
        var ink = primary ? Color.White : style is ButtonStyle.Soft or ButtonStyle.Plain ? p.Accent : p.Text;
        if (hover && Enabled)
        {
            fill = primary ? ControlPaint.Light(fill, .15f) : p.Tint;
            if (!primary) ink = p.Accent;
        }
        if (pressed && Enabled) fill = ControlPaint.Dark(fill, .08f);
        if (!Enabled) { ink = p.Muted; fill = p.Field; }
        if (SystemInformation.HighContrast && primary && Enabled) ink = SystemColors.HighlightText;
        var border = hover && Enabled && !primary ? p.Accent : style == ButtonStyle.Normal ? p.Border : fill;
        var g = e.Graphics;
        g.Clear(BackColor);
        Ui.FillRound(g, ClientSize, 6, fill, border);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        int x = Math.Max(0, (Width - IconWidth - Gap - Caption.Width) / 2);
        if (IconWidth > 0)
        {
            if (glyph == Folder)
                DrawFolder(g, x, ink);
            else
                TextRenderer.DrawText(g, glyph, Ui.Icons, new Rectangle(x, 0, IconWidth, Height), ink, flags | TextFormatFlags.HorizontalCenter);
            x += IconWidth + Gap;
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height), ink, flags);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4), ink, fill);
    }
}
