using PhoenixToolkit.Models;
using PhoenixToolkit.Services;

namespace PhoenixToolkit;

public sealed class ApplicationSettingsDialog : Form
{
    private readonly ComboBox closeBehaviorPreferenceComboBox = Choice("closeBehaviorPreferenceComboBox");
    private readonly ComboBox themeComboBox = Choice("themeComboBox");

    public ApplicationSettingsDialog()
    {
        var config = ConfigService.Load();
        closeBehaviorPreferenceComboBox.Items.AddRange([CloseBehaviorPreference.AskEveryTime,
            CloseBehaviorPreference.ExitApplication, CloseBehaviorPreference.MinimizeToTray]);
        closeBehaviorPreferenceComboBox.Format += (_, e) => e.Value = e.ListItem switch
        {
            CloseBehaviorPreference.ExitApplication => "直接彻底退出",
            CloseBehaviorPreference.MinimizeToTray => "直接最小化到系统托盘",
            _ => "每次关闭时询问"
        };
        closeBehaviorPreferenceComboBox.SelectedItem = config.CloseBehaviorPreference;
        themeComboBox.Items.AddRange([ThemePreference.System, ThemePreference.Light, ThemePreference.Dark]);
        themeComboBox.Format += (_, e) => e.Value = e.ListItem switch
        {
            ThemePreference.Light => "浅色", ThemePreference.Dark => "深色", _ => "跟随系统"
        };
        themeComboBox.SelectedItem = config.Theme;
        themeComboBox.SelectedIndexChanged += (_, _) => Ui.Apply(this, SelectedTheme);

        var layout = Ui.Grid(4, 0, 0);
        var heading = Ui.HeadingRow("\uE713", "外观与行为");
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 2);
        AddChoice(1, "界面主题", themeComboBox);
        AddChoice(2, "关闭窗口时", closeBehaviorPreferenceComboBox);
        var save = new ActionButton("保存", style: ButtonStyle.Primary) { Name = "settingsSaveButton" };
        save.Click += (_, _) => SaveSelectedCloseBehaviorPreference();
        var cancel = new ActionButton("取消") { Name = "settingsCancelButton", DialogResult = DialogResult.Cancel };
        var actions = Ui.Actions(save, cancel);
        layout.Controls.Add(actions, 0, 3);
        layout.SetColumnSpan(actions, 2);
        AcceptButton = save;
        CancelButton = cancel;
        Ui.Dialog(this, "软件设置", layout, SelectedTheme);

        void AddChoice(int row, string text, ComboBox combo)
        {
            var label = Ui.Label(text);
            label.Margin = new Padding(0, 14, 22, 0);
            combo.AccessibleName = text;
            layout.Controls.Add(label, 0, row);
            layout.Controls.Add(combo, 1, row);
        }
    }

    private static ComboBox Choice(string name)
    {
        var combo = new ComboBox
        {
            Name = name, DropDownStyle = ComboBoxStyle.DropDownList, FormattingEnabled = true,
            FlatStyle = FlatStyle.Flat, Width = Ui.Body.Height * 13, Margin = new Padding(0, 14, 0, 0),
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Ui.Body.Height + 8
        };
        combo.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var selected = e.State.HasFlag(DrawItemState.Selected) && !e.State.HasFlag(DrawItemState.ComboBoxEdit);
            var ink = selected ? SystemColors.HighlightText : combo.ForeColor;
            using var brush = new SolidBrush(selected ? SystemColors.Highlight : combo.BackColor);
            e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font, e.Bounds, ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        };
        return combo;
    }

    public CloseBehaviorPreference SelectedCloseBehaviorPreference =>
        closeBehaviorPreferenceComboBox.SelectedItem is CloseBehaviorPreference value ? value : CloseBehaviorPreference.AskEveryTime;

    internal ThemePreference SelectedTheme => themeComboBox.SelectedItem is ThemePreference value ? value : ThemePreference.System;

    public void SaveSelectedCloseBehaviorPreference()
    {
        var config = ConfigService.Load();
        ConfigService.Save(config with { CloseBehaviorPreference = SelectedCloseBehaviorPreference, Theme = SelectedTheme });
        DialogResult = DialogResult.OK;
    }
}
