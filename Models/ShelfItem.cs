using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;
using Dropperch.Services;

namespace Dropperch.Models;

/// <summary>선반 항목의 종류.</summary>
public enum ShelfItemKind
{
    File,
    Folder,
    Text
}

/// <summary>선반에 담긴 항목 하나(파일·폴더·텍스트). JSON 저장 대상이자 카드 UI의 바인딩 원본.</summary>
public sealed class ShelfItem : INotifyPropertyChanged
{
    #region 필드

    private bool _isPinned;
    private bool _isMissing;
    private bool _isSelected;
    private ImageSource? _thumbnail;

    #endregion

    #region 저장되는 속성

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ShelfItemKind Kind { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? FilePath { get; set; }
    public string? TextContent { get; set; }
    public long SizeBytes { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.Now;

    /// <summary>고정되면 "비우기"에서 제외된다.</summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PinIcon));
            OnPropertyChanged(nameof(PinTooltip));
        }
    }

    #endregion

    #region 런타임 상태 (저장 안 함)

    /// <summary>다중 선택 체크 상태. 일괄 작업(드래그·ZIP·모으기·삭제)의 대상이 된다.</summary>
    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    [JsonIgnore]
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasThumbnail));
        }
    }

    /// <summary>원본 파일/폴더가 사라졌는지 여부.</summary>
    [JsonIgnore]
    public bool IsMissing
    {
        get => _isMissing;
        set
        {
            if (_isMissing == value) return;
            _isMissing = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SubtitleText));
        }
    }

    #endregion

    #region 표시용 속성

    [JsonIgnore] public bool HasThumbnail => Thumbnail is not null;
    [JsonIgnore] public string PinIcon => IsPinned ? "📌" : "📍";
    [JsonIgnore] public string PinTooltip => IsPinned ? Loc.T("pin_off") : Loc.T("pin_on");

    /// <summary>이미지 파일 여부(카드 헤더 색·라벨 구분용).</summary>
    [JsonIgnore]
    public bool IsImage => Kind == ShelfItemKind.File && ThumbnailService.IsImageFile(FilePath);

    /// <summary>카드 헤더 색상 결정용 키: file / image / folder / text.</summary>
    [JsonIgnore]
    public string TypeKey => Kind switch
    {
        ShelfItemKind.Folder => "folder",
        ShelfItemKind.Text => "text",
        _ => IsImage ? "image" : "file"
    };

    [JsonIgnore]
    public string TypeLabel => TypeKey switch
    {
        "folder" => Loc.T("f_folder"),
        "text" => Loc.T("f_text"),
        "image" => Loc.T("f_image"),
        _ => Loc.T("f_file")
    };

    /// <summary>"방금 전 / 5분 전 / 3시간 전 / 2일 전" 형태의 경과 시간.</summary>
    [JsonIgnore]
    public string AgeText
    {
        get
        {
            var span = DateTime.Now - AddedAt;
            if (span.TotalMinutes < 1) return Loc.T("age_now");
            if (span.TotalHours < 1) return Loc.T("age_m", (int)span.TotalMinutes);
            if (span.TotalDays < 1) return Loc.T("age_h", (int)span.TotalHours);
            return Loc.T("age_d", (int)span.TotalDays);
        }
    }

    /// <summary>텍스트 카드에 보여줄 미리보기(앞 200자).</summary>
    [JsonIgnore]
    public string PreviewText
    {
        get
        {
            var t = TextContent?.Trim() ?? string.Empty;
            return t.Length > 200 ? t[..200] + "…" : t;
        }
    }

    /// <summary>파일/폴더 카드의 확장자 배지 문구.</summary>
    [JsonIgnore]
    public string BadgeText
    {
        get
        {
            if (Kind == ShelfItemKind.Folder) return "DIR";
            if (Kind == ShelfItemKind.Text) return "TXT";
            var ext = Path.GetExtension(FilePath ?? string.Empty).TrimStart('.').ToUpperInvariant();
            if (string.IsNullOrEmpty(ext)) return "FILE";
            return ext.Length > 4 ? ext[..4] : ext;
        }
    }

    [JsonIgnore]
    public string SubtitleText
    {
        get
        {
            if (IsMissing) return Loc.T("missing");

            if (Kind == ShelfItemKind.Text)
                return Loc.T("chars", TextContent?.Length ?? 0);

            var parent = Path.GetFileName(Path.GetDirectoryName(FilePath ?? string.Empty));
            var head = Kind == ShelfItemKind.Folder ? null : FormatSize(SizeBytes);
            return string.Join(" · ", new[] { head, parent }.Where(s => !string.IsNullOrEmpty(s)));
        }
    }

    #endregion

    #region 동작

    /// <summary>원본 존재 여부와 파일 크기를 디스크 기준으로 다시 읽는다.</summary>
    public void RefreshExistence()
    {
        IsMissing = Kind switch
        {
            ShelfItemKind.File => string.IsNullOrWhiteSpace(FilePath) || !File.Exists(FilePath),
            ShelfItemKind.Folder => string.IsNullOrWhiteSpace(FilePath) || !Directory.Exists(FilePath),
            _ => false
        };

        if (Kind == ShelfItemKind.File && !IsMissing)
        {
            try { SizeBytes = new FileInfo(FilePath!).Length; } catch { /* 크기 갱신 실패는 무시 */ }
            OnPropertyChanged(nameof(SubtitleText));
        }
    }

    /// <summary>경과 시간 표시를 갱신하라고 UI에 알린다(타이머에서 호출).</summary>
    public void RefreshAge() => OnPropertyChanged(nameof(AgeText));

    /// <summary>언어가 바뀌었을 때 문구가 들어간 표시 속성을 다시 읽게 한다.</summary>
    public void RefreshLanguage()
    {
        OnPropertyChanged(nameof(TypeLabel));
        OnPropertyChanged(nameof(AgeText));
        OnPropertyChanged(nameof(SubtitleText));
        OnPropertyChanged(nameof(PinTooltip));
    }

    /// <summary>검색어가 제목·경로·텍스트 어디든 포함되는지.</summary>
    public bool Matches(string query)
        => string.IsNullOrWhiteSpace(query)
           || Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
           || (FilePath?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false)
           || (TextContent?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false);

    /// <summary>파일/폴더가 실제로 존재해 드래그·묶기 대상이 될 수 있는지.</summary>
    public bool IsUsablePath()
        => !string.IsNullOrWhiteSpace(FilePath)
           && ((Kind == ShelfItemKind.File && File.Exists(FilePath))
               || (Kind == ShelfItemKind.Folder && Directory.Exists(FilePath)));

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }

    #endregion

    #region INotifyPropertyChanged

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    #endregion
}
