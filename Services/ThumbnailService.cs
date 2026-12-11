using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dropperch.Services;

/// <summary>이미지 파일의 썸네일을 백그라운드에서 만든다.</summary>
public static class ThumbnailService
{
    /// <summary>카드 미리보기 폭(px). 카드 폭(약 340)에 맞춘 값.</summary>
    private const int DecodeWidth = 320;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico", ".tif", ".tiff"
    };

    public static bool IsImageFile(string? path)
        => !string.IsNullOrWhiteSpace(path) && ImageExtensions.Contains(Path.GetExtension(path));

    public static Task<ImageSource?> LoadThumbnailAsync(string? path)
    {
        return Task.Run<ImageSource?>(() =>
        {
            if (!IsImageFile(path) || !File.Exists(path)) return null;

            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(path!, UriKind.Absolute);
                bitmap.DecodePixelWidth = DecodeWidth;
                bitmap.CacheOption = BitmapCacheOption.OnLoad; // 파일 핸들을 즉시 해제
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.EndInit();
                bitmap.Freeze(); // 다른 스레드(UI)에서 사용 가능하도록
                return bitmap;
            }
            catch
            {
                return null;
            }
        });
    }
}
