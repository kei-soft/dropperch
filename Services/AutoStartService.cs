using Microsoft.Win32;

namespace Dropperch.Services;

/// <summary>윈도우 로그인 시 자동 실행 등록(HKCU\...\Run). 관리자 권한이 필요 없다.</summary>
public static class AutoStartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Dropperch";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    /// <summary>켜면 "실행파일 --tray" 를 등록해, 부팅 후 창 없이 트레이로만 시작한다.</summary>
    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled && Environment.ProcessPath is { } exe)
            key.SetValue(ValueName, $"\"{exe}\" {App.TrayArg}");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
