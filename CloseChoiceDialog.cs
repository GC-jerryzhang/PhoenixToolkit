using PhoenixToolkit.Models;
using PhoenixToolkit.Services;

namespace PhoenixToolkit;

public sealed class CloseChoiceDialog : Form
{
    public CloseBehaviorAction SelectedAction { get; private set; } = CloseBehaviorAction.PromptUser;

    public CloseChoiceDialog(ThemePreference theme = ThemePreference.System)
    {
        var layout = Ui.Grid(3, 0);
        layout.Controls.Add(Ui.HeadingRow("\uE7F4", "关闭 Phoenix 测试辅助工具？"), 0, 0);
        var message = Ui.Label("最小化后，可从系统托盘重新打开。\n彻底退出不会停用已安装的计划任务。", Tone.Muted);
        message.Margin = new Padding(0, 12, 0, 0);
        layout.Controls.Add(message, 0, 1);
        var tray = new ActionButton("最小化到系统托盘", style: ButtonStyle.Primary);
        var exit = new ActionButton("彻底退出");
        tray.Click += (_, _) => Choose(CloseBehaviorAction.MinimizeToTray);
        exit.Click += (_, _) => Choose(CloseBehaviorAction.ExitApplication);
        layout.Controls.Add(Ui.Actions(tray, exit), 0, 2);
        Ui.Dialog(this, "关闭确认", layout, theme);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData != Keys.Escape) return base.ProcessDialogKey(keyData);
        DialogResult = DialogResult.Cancel;
        Close();
        return true;
    }

    private void Choose(CloseBehaviorAction action)
    {
        SelectedAction = action;
        DialogResult = DialogResult.OK;
        Close();
    }
}
