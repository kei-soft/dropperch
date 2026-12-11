using System.IO;
using System.Windows;
using System.Windows.Media;

namespace Dropperch.Services;

/// <summary>
/// 라이트/다크 테마 전환. 리소스의 브러시 색만 바꾸므로 XAML 은 그대로 두고 즉시 반영된다.
/// 선택값은 %LocalAppData%\Dropperch\theme.txt 에 저장한다.
/// </summary>
public static class ThemeService
{
    private static readonly string SettingFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dropperch", "theme.txt");

    // 브러시 키 → (라이트, 다크). 키 목록은 Themes/LightTheme.xaml 과 맞춘다.
    private static readonly Dictionary<string, (string Light, string Dark)> Palette = new()
    {
        ["BgPrimaryBrush"]     = ("#F7F9FC", "#0F172A"),
        ["BgCardBrush"]        = ("#FFFFFF", "#1E293B"),
        ["BgHoverBrush"]       = ("#F1F5F9", "#334155"),
        ["BgSubtleBrush"]      = ("#EEF2F6", "#273449"),
        ["AccentHoverBrush"]   = ("#0284C7", "#38BDF8"),
        ["AccentLightBrush"]   = ("#E0F2FE", "#0C4A6E"),
        ["TextPrimaryBrush"]   = ("#0F172A", "#F1F5F9"),
        ["TextSecondaryBrush"] = ("#475569", "#CBD5E1"),
        ["TextMutedBrush"]     = ("#94A3B8", "#64748B"),
        ["BorderBrush"]        = ("#E2E8F0", "#334155"),
        ["DangerLightBrush"]   = ("#FEE2E2", "#7F1D1D"),
        ["DropOverlayBrush"]   = ("#E6E0F2FE", "#E60C4A6E"),
    };

    public static bool IsDark { get; private set; }

    /// <summary>저장된 테마를 읽어 적용한다(시작 시 1회).</summary>
    public static void LoadSaved()
    {
        bool dark = false;
        try { dark = File.Exists(SettingFile) && File.ReadAllText(SettingFile).Trim() == "dark"; } catch { }
        Apply(dark);
    }

    public static void Toggle() => Apply(!IsDark, save: true);

    private static void Apply(bool dark, bool save = false)
    {
        IsDark = dark;
        foreach (var (key, (light, darkColor)) in Palette)
        {
            // 스타일이 봉인되면 기존 브러시가 Freeze 되므로, 새 브러시로 교체(XAML 은 DynamicResource 사용)
            var color = (Color)ColorConverter.ConvertFromString(dark ? darkColor : light);
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }

        if (!save) return;
        try { File.WriteAllText(SettingFile, dark ? "dark" : "light"); } catch { }
    }
}
