using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Dropperch.Services;

/// <summary>
/// 시계 옆(알림 영역) 트레이 아이콘. 좌클릭=선반 보이기/숨기기, 우클릭 메뉴=자동 실행·종료.
/// WPF 에 트레이 기본 기능이 없어 WinForms NotifyIcon 을 쓴다.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly string _hotkeyText;
    private readonly Forms.ToolStripMenuItem _toggleItem = new();
    private readonly Forms.ToolStripMenuItem _autoStartItem = new() { CheckOnClick = true };
    private readonly Forms.ToolStripMenuItem _langItem = new("한국어 / English");
    private readonly Forms.ToolStripMenuItem _exitItem = new();
    private bool _hintShown;

    /// <summary>아이콘 좌클릭 / "열기·숨기기" 메뉴.</summary>
    public event Action? ToggleRequested;

    /// <summary>"종료" 메뉴.</summary>
    public event Action? ExitRequested;

    public TrayService(string hotkeyText)
    {
        _hotkeyText = hotkeyText;

        _toggleItem.Click += (_, _) => ToggleRequested?.Invoke();
        _exitItem.Click += (_, _) => ExitRequested?.Invoke();
        _langItem.Click += (_, _) => Loc.Toggle();

        _autoStartItem.Checked = AutoStartService.IsEnabled();
        _autoStartItem.CheckedChanged += (_, _) => AutoStartService.SetEnabled(_autoStartItem.Checked);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange([_toggleItem, _autoStartItem, _langItem, new Forms.ToolStripSeparator(), _exitItem]);

        _icon = new Forms.NotifyIcon { Icon = CreateIcon(), ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ToggleRequested?.Invoke();
        };

        Loc.Changed += RefreshTexts; // 언어가 바뀌면 메뉴 문구도 바꾼다
        RefreshTexts();
    }

    private void RefreshTexts()
    {
        _toggleItem.Text = Loc.T("tray_toggle", _hotkeyText);
        _autoStartItem.Text = Loc.T("tray_auto");
        _exitItem.Text = Loc.T("tray_exit");
        _icon.Text = $"{Loc.T("app_name")} ({_hotkeyText})";
    }

    /// <summary>창을 트레이로 숨길 때 처음 한 번만 "계속 실행 중" 안내를 띄운다.</summary>
    public void ShowHideHintOnce()
    {
        if (_hintShown) return;
        _hintShown = true;
        _icon.ShowBalloonTip(2500, Loc.T("app_name"), Loc.T("tray_hint"), Forms.ToolTipIcon.Info);
    }

    /// <summary>exe 에 포함된 앱 아이콘(Assets/app.ico)을 트레이 크기에 맞게 읽는다.</summary>
    private static Drawing.Icon CreateIcon()
    {
        var stream = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/Assets/app.ico")).Stream;
        using (stream) return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        Loc.Changed -= RefreshTexts;
        _icon.Visible = false; // 종료 후 트레이에 유령 아이콘이 남지 않게
        _icon.Dispose();
    }
}
