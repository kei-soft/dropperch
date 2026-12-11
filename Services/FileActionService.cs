using System.IO;
using System.IO.Compression;
using System.Windows.Media.Imaging;
using Dropperch.Models;

namespace Dropperch.Services;

/// <summary>클립보드 이미지 저장, ZIP 묶기, 폴더로 복사, 임시 파일 정리를 담당한다.</summary>
public sealed class FileActionService
{
    private readonly string _tempClipDirectory;

    public FileActionService()
    {
        _tempClipDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Dropperch",
            "TempClips");
        Directory.CreateDirectory(_tempClipDirectory);
    }

    #region 클립보드 임시 파일

    /// <summary>클립보드 이미지를 TempClips 에 PNG 로 저장하고 경로를 돌려준다.</summary>
    public string SaveBitmapSourceAsTempPng(BitmapSource image)
    {
        Directory.CreateDirectory(_tempClipDirectory);
        var fullPath = Path.Combine(_tempClipDirectory, $"{Loc.T("shot_prefix")}{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");

        using var fileStream = File.Create(fullPath);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(fileStream);
        return fullPath;
    }

    /// <summary>선반에 없고 <paramref name="maxAge"/> 보다 오래된 임시 PNG 를 지운다(시작 시 호출).</summary>
    public void CleanupTempClips(IEnumerable<ShelfItem> shelfItems, TimeSpan maxAge)
    {
        var inUse = shelfItems
            .Select(i => i.FilePath)
            .Where(p => !string.IsNullOrEmpty(p))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(_tempClipDirectory))
        {
            try
            {
                if (!inUse.Contains(file) && DateTime.Now - File.GetLastWriteTime(file) > maxAge)
                    File.Delete(file);
            }
            catch { /* 사용 중인 파일은 다음 기회에 */ }
        }
    }

    /// <summary>항목이 TempClips 안의 임시 파일이면 삭제한다(선반에서 뺄 때 호출).</summary>
    public void DeleteIfTempClip(ShelfItem item)
    {
        if (item.Kind != ShelfItemKind.File || string.IsNullOrEmpty(item.FilePath)) return;
        if (!IsInside(_tempClipDirectory, item.FilePath)) return;

        try { File.Delete(item.FilePath); } catch { }
    }

    #endregion

    #region 폴더로 모으기 (복사)

    /// <returns>(복사 성공 수, 건너뛴 수)</returns>
    public Task<(int succeeded, int skipped)> CopyToFolderAsync(IEnumerable<ShelfItem> items, string destinationFolder)
    {
        var targets = items.Where(i => i.Kind is ShelfItemKind.File or ShelfItemKind.Folder)
                           .Where(i => !string.IsNullOrWhiteSpace(i.FilePath))
                           .ToList();

        return Task.Run(() =>
        {
            Directory.CreateDirectory(destinationFolder);
            int succeeded = 0, skipped = 0;

            foreach (var item in targets)
            {
                var source = item.FilePath!;
                try
                {
                    if (item.Kind == ShelfItemKind.File && File.Exists(source))
                    {
                        File.Copy(source, GetUniquePath(destinationFolder, Path.GetFileName(source), isDirectory: false));
                        succeeded++;
                    }
                    else if (item.Kind == ShelfItemKind.Folder && Directory.Exists(source)
                             && !IsInside(source, destinationFolder)) // 자기 자신 안으로 복사 → 무한 재귀 방지
                    {
                        var name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                        CopyDirectory(source, GetUniquePath(destinationFolder, name, isDirectory: true));
                        succeeded++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch
                {
                    skipped++;
                }
            }

            return (succeeded, skipped);
        });
    }

    #endregion

    #region ZIP 묶기

    /// <returns>ZIP 에 담긴 선반 항목 수</returns>
    public Task<int> CreateZipArchiveAsync(IEnumerable<ShelfItem> items, string zipFilePath)
    {
        var targets = items.Where(i => i.Kind is ShelfItemKind.File or ShelfItemKind.Folder)
                           .Where(i => !string.IsNullOrWhiteSpace(i.FilePath))
                           .ToList();

        return Task.Run(() =>
        {
            if (File.Exists(zipFilePath)) File.Delete(zipFilePath);

            int added = 0;
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using var archive = ZipFile.Open(zipFilePath, ZipArchiveMode.Create);
            foreach (var item in targets)
            {
                var path = item.FilePath!;

                if (item.Kind == ShelfItemKind.File && File.Exists(path))
                {
                    archive.CreateEntryFromFile(path, EnsureUniqueEntryName(Path.GetFileName(path), usedNames), CompressionLevel.Optimal);
                    added++;
                }
                else if (item.Kind == ShelfItemKind.Folder && Directory.Exists(path))
                {
                    var root = EnsureUniqueEntryName(Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), usedNames);
                    var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).ToList();

                    if (files.Count == 0) archive.CreateEntry(root + "/"); // 빈 폴더도 보존

                    foreach (var file in files)
                    {
                        var entry = Path.Combine(root, Path.GetRelativePath(path, file)).Replace('\\', '/');
                        archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
                    }
                    added++;
                }
            }

            return added;
        });
    }

    #endregion

    #region 경로 유틸

    /// <summary><paramref name="path"/> 가 <paramref name="parent"/> 와 같거나 그 하위인지.</summary>
    private static bool IsInside(string parent, string path)
    {
        var p = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var c = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return c.StartsWith(p, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>이름 충돌 시 "이름 (1).확장자" 로 비어 있는 경로를 찾는다.</summary>
    private static string GetUniquePath(string folder, string name, bool isDirectory)
    {
        bool Exists(string p) => isDirectory ? Directory.Exists(p) : File.Exists(p);

        var candidate = Path.Combine(folder, name);
        if (!Exists(candidate)) return candidate;

        var stem = isDirectory ? name : Path.GetFileNameWithoutExtension(name);
        var ext = isDirectory ? string.Empty : Path.GetExtension(name);
        for (int n = 1; ; n++)
        {
            candidate = Path.Combine(folder, $"{stem} ({n}){ext}");
            if (!Exists(candidate)) return candidate;
        }
    }

    private static string EnsureUniqueEntryName(string name, HashSet<string> usedNames)
    {
        if (usedNames.Add(name)) return name;

        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (int n = 1; ; n++)
        {
            var candidate = $"{stem} ({n}){ext}";
            if (usedNames.Add(candidate)) return candidate;
        }
    }

    /// <summary>폴더를 재귀 복사한다. 링크(reparse point)는 순환 방지를 위해 건너뛴다.</summary>
    private static void CopyDirectory(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);

        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)));

        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            if (new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            CopyDirectory(dir, Path.Combine(destDir, Path.GetFileName(dir)));
        }
    }

    #endregion
}
