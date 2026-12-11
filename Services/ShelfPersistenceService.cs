using System.IO;
using System.Text.Json;
using Dropperch.Models;

namespace Dropperch.Services;

/// <summary>선반 상태를 %LocalAppData%\Dropperch\shelf.json 에 저장/복원한다.</summary>
public sealed class ShelfPersistenceService
{
    #region 필드

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _storageFilePath;

    /// <summary>동시 저장이 같은 .tmp 파일을 건드리지 않도록 직렬화.</summary>
    private readonly object _saveLock = new();

    #endregion

    public ShelfPersistenceService()
    {
        var appDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Dropperch");
        Directory.CreateDirectory(appDir);
        _storageFilePath = Path.Combine(appDir, "shelf.json");
    }

    #region 불러오기

    public async Task<List<ShelfItem>> LoadAsync()
    {
        if (!File.Exists(_storageFilePath)) return [];

        try
        {
            await using var stream = File.OpenRead(_storageFilePath);
            return await JsonSerializer.DeserializeAsync<List<ShelfItem>>(stream, JsonOptions) ?? [];
        }
        catch
        {
            // 손상된 파일은 백업해 두고 빈 선반으로 시작 (데이터 덮어쓰기 방지)
            try { File.Move(_storageFilePath, _storageFilePath + ".bak", overwrite: true); } catch { }
            return [];
        }
    }

    #endregion

    #region 저장

    /// <summary>UI 스레드에서 스냅샷을 뜬 뒤 백그라운드에서 기록한다.</summary>
    public Task SaveAsync(IEnumerable<ShelfItem> items)
    {
        var snapshot = items.ToList();
        return Task.Run(() => Save(snapshot));
    }

    /// <summary>동기 저장. 앱 종료 시 저장이 끊기지 않도록 Closing 에서 사용.</summary>
    public void Save(IReadOnlyCollection<ShelfItem> items)
    {
        lock (_saveLock)
        {
            try
            {
                var tempPath = _storageFilePath + ".tmp";
                File.WriteAllText(tempPath, JsonSerializer.Serialize(items, JsonOptions));
                File.Move(tempPath, _storageFilePath, overwrite: true);
            }
            catch
            {
                // 저장 실패가 UI 작업을 막지 않도록 무시
            }
        }
    }

    #endregion
}
