using PhoenixToolkit.Models;

namespace PhoenixToolkit;

public sealed class CleanupResultDialog : Form
{
    private const int DialogWidth = 760;
    private const int DialogHeight = 520;

    public CleanupResultDialog(string resultText, ThemePreference theme = ThemePreference.System)
    {
        var contentTextBox = new TextBox
        {
            Name = "cleanupResultTextBox",
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = Ui.Body,
            BorderStyle = BorderStyle.None,
            Margin = new Padding(0, 12, 0, 12),
            Text = resultText
        };

        var confirmButton = new ActionButton("确定", style: ButtonStyle.Primary)
        {
            Name = "cleanupResultConfirmButton",
            MinimumSize = new Size(96, 32),
            DialogResult = DialogResult.OK
        };
        var actionsPanel = Ui.Actions(confirmButton);
        actionsPanel.Name = "cleanupResultActionsPanel";
        actionsPanel.Margin = Padding.Empty;

        var rootLayout = new TableLayoutPanel
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            RowCount = 3
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle());
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle());
        rootLayout.Controls.Add(Ui.HeadingRow("\uE9D5", "清理结果"), 0, 0);
        rootLayout.Controls.Add(contentTextBox, 0, 1);
        rootLayout.Controls.Add(actionsPanel, 0, 2);

        AcceptButton = confirmButton;
        CancelButton = confirmButton;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(DialogWidth, DialogHeight);
        Controls.Add(rootLayout);
        ActiveControl = confirmButton;
        Font = Ui.Body;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        MaximumSize = Size;
        MinimumSize = Size;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "清理结果";
        Ui.Apply(this, theme);
    }
}
