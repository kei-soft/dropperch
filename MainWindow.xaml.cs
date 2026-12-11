using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Dropperch.Models;
using Dropperch.Services;
using Microsoft.Win32;

namespace Dropperch;

/// <summary>드롭퍼치 메인 창: 담기(드롭·클립보드) → 보관 → 꺼내기(드래그 아웃·ZIP·폴더 모으기).</summary>
public partial class MainWindow : Window
{
    #region 상수 / 필드

    private const double ExpandedWidth = 370;
    private const double CompactWidth = 88;

    /// <summary>선반에 없는 임시 클립보드 PNG 를 보관하는 기간.</summary>
    private static readonly TimeSpan TempClipMaxAge = TimeSpan.FromDays(7);

    private readonly ObservableCollection<ShelfItem> _items = [];
    private readonly ICollectionView _view;                       // 검색·종류 필터가 적용된 뷰
    private readonly ShelfPersistenceService _persistenceService = new();
    private readonly FileActionService _fileActionService = new();
    private readonly DispatcherTimer _ageTimer = new() { Interval = TimeSpan.FromMinutes(1) };

    private Point _dragStartPoint;
    private ShelfItem? _dragCandidateItem;
    private bool _isDragAllCandidate;
    private bool _isInternalDrag;       // 내가 시작한 드래그가 내 창에 다시 떨어지는 것을 막는다
    private bool _isCompactMode;
    private double _lastExpandedWidth = ExpandedWidth;
    /// <summary>이 파일이 있으면 첫 실행 안내를 이미 본 것.</summary>
    private static readonly string GuideDoneFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dropperch", "guide.done");

    private string _typeFilter = "all"; // all / file / image / folder / text

    // 트레이 상주 / 전역 단축키
    private const string HotkeyText = "Ctrl+Shift+D";
    private const int HotkeyId = 0x4453;
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002, ModShift = 0x0004, ModNoRepeat = 0x4000, VkD = 0x44;

    private readonly TrayService _tray = new(HotkeyText);
    private bool _loaded;        // 저장된 선반을 다 읽었는지(읽기 전 저장으로 데이터를 덮어쓰지 않게)
    private bool _exiting;       // true 일 때만 ✕ 가 진짜 종료가 된다
    private bool _hotkeyFailed;  // 단축키가 이미 다른 프로그램에서 쓰이는 경우

    #endregion

    #region 초기화 / 종료

    public MainWindow()
    {
        Loc.LoadSaved();            // XAML 이 읽기 전에 언어 리소스부터 채운다
        InitializeComponent();
        ThemeService.LoadSaved();
        ThemeButton.Content = ThemeService.IsDark ? "☀" : "🌙";

        _view = CollectionViewSource.GetDefaultView(_items);
        _view.Filter = FilterItem;
        ShelfItemsControl.ItemsSource = _view;

        _items.CollectionChanged += (_, _) => UpdateShelfState();
        _ageTimer.Tick += (_, _) => { foreach (var i in _items) i.RefreshAge(); };

        _tray.ToggleRequested += () => ToggleShelf(requireActive: false);
        _tray.ExitRequested += ExitApp;
        Loc.Changed += ApplyLanguage;
        ApplyLanguage();
        Application.Current.SessionEnding += (_, _) => _exiting = true; // 윈도우 종료를 막지 않도록
    }

    /// <summary>창 핸들이 만들어지면(표시 전) 단축키를 등록하고 저장된 선반을 읽는다.</summary>
    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        _hotkeyFailed = !RegisterHotKey(hwnd, HotkeyId, ModControl | ModShift | ModNoRepeat, VkD);

        await LoadShelfAsync();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        DockToRightEdge();
        if (!File.Exists(GuideDoneFile)) GuideOverlay.Visibility = Visibility.Visible; // 첫 실행 안내
        if (_hotkeyFailed) ShowBanner(Loc.T("b_hotkey", HotkeyText), isError: true);
    }

    private async Task LoadShelfAsync()
    {
        foreach (var item in await _persistenceService.LoadAsync())
        {
            item.RefreshExistence();
            _items.Add(item);
            _ = LoadThumbnailForItemAsync(item);
        }

        _fileActionService.CleanupTempClips(_items, TempClipMaxAge);
        _ageTimer.Start();
        _loaded = true;
        UpdateShelfState();
    }

    /// <summary>✕ 는 종료가 아니라 트레이로 숨기기. 진짜 종료(트레이 메뉴·윈도우 종료)일 때만 저장 후 닫는다.</summary>
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _ageTimer.Stop();
        UnregisterHotKey(new WindowInteropHelper(this).Handle, HotkeyId);
        _tray.Dispose();
        if (_loaded) _persistenceService.Save(_items); // 종료 시에는 비동기 저장이 끊길 수 있어 동기 저장
    }

    #endregion

    #region 트레이 / 전역 단축키

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            ToggleShelf(requireActive: true);
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>선반을 보이게 하고 맨 앞으로 가져온다(숨김·최소화 상태 모두 복구).</summary>
    public void ShowShelf()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;

        // 다른 앱이 포커스를 쥐고 있어도 앞으로 나오도록 잠깐 Topmost 를 거친다.
        Topmost = true;
        Activate();
        Topmost = TopmostToggle.IsChecked == true;
    }

    /// <summary>
    /// 보이면 숨기고, 숨겨져 있으면 띄운다.
    /// <paramref name="requireActive"/> 가 true(단축키)면 보이지만 다른 창 뒤에 있을 때는 숨기지 않고 앞으로 가져온다.
    /// 트레이 클릭은 클릭 순간 창이 비활성이 되므로 false 로 호출한다.
    /// </summary>
    private void ToggleShelf(bool requireActive)
    {
        bool visible = IsVisible && WindowState != WindowState.Minimized;
        if (visible && (!requireActive || IsActive)) HideToTray();
        else ShowShelf();
    }

    private void HideToTray()
    {
        if (_loaded) _ = SaveAsync();
        Hide();
        _tray.ShowHideHintOnce();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    #endregion

    #region 화면 상태 / 알림

    /// <summary>항목 수·버튼 활성화·빈 화면 표시를 현재 선반 상태에 맞춘다.</summary>
    private void UpdateShelfState()
    {
        var targets = GetTargetItems();
        int validCount = targets.Count(i => i.IsUsablePath());
        bool hasSelection = _items.Any(i => i.IsSelected);

        CountBadgeText.Text = Loc.T("count_fmt", _items.Count);
        CompactCountText.Text = Loc.T("count_fmt", _items.Count);
        DragAllHandleText.Text = hasSelection
            ? Loc.T("handle_sel", validCount)
            : Loc.T("handle_all", validCount);
        ClearButton.Content = hasSelection ? Loc.T("clear_sel") : Loc.T("clear_btn");
        SelectAllButton.Content = hasSelection ? Loc.T("sel_none") : Loc.T("sel_all");

        bool isEmpty = _items.Count == 0;
        EmptyStatePanel.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        ItemsScrollViewer.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;

        bool hasFiles = validCount > 0;
        ZipButton.IsEnabled = hasFiles;
        GatherButton.IsEnabled = hasFiles;
        ClearButton.IsEnabled = _items.Count > 0;
        DragAllHandle.Opacity = CompactDragAllHandle.Opacity = hasFiles ? 1.0 : 0.45;
    }

    private void ShowBanner(string message, bool isError = false)
    {
        StatusBannerText.Text = message;
        StatusBanner.Background = (Brush)FindResource(isError ? "DangerLightBrush" : "AccentLightBrush");
        StatusBanner.BorderBrush = (Brush)FindResource(isError ? "DangerBrush" : "AccentBrush");
        StatusBannerText.Foreground = (Brush)FindResource(isError ? "DangerBrush" : "TextPrimaryBrush");
        StatusBanner.Visibility = Visibility.Visible;
    }

    private void DismissBannerButton_Click(object sender, RoutedEventArgs e)
        => StatusBanner.Visibility = Visibility.Collapsed;

    private Task SaveAsync() => _persistenceService.SaveAsync(_items);

    #endregion

    #region 타이틀바 / 창 모드

    private void DockToRightEdge()
    {
        var workArea = SystemParameters.WorkArea;
        Height = Math.Min(680, workArea.Height - 24);
        Left = workArea.Right - Width - 8;
        Top = workArea.Top + Math.Max(12, (workArea.Height - Height) / 2);
    }

    private void TopmostToggle_Changed(object sender, RoutedEventArgs e) => Topmost = TopmostToggle.IsChecked == true;
    private void DockRightButton_Click(object sender, RoutedEventArgs e) => DockToRightEdge();
    private void CompactToggleButton_Click(object sender, RoutedEventArgs e) => SetCompactMode(!_isCompactMode);
    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>컴팩트(미니 바구니)와 펼침 모드를 전환한다. 오른쪽 가장자리를 기준으로 폭을 바꾼다.</summary>
    private void SetCompactMode(bool compact)
    {
        if (_isCompactMode == compact) return;
        _isCompactMode = compact;

        var rightEdge = Left + Width;
        if (compact)
        {
            _lastExpandedWidth = Math.Max(ExpandedWidth, Width);
            FullModePanel.Visibility = Visibility.Collapsed;
            CompactModePanel.Visibility = Visibility.Visible;
            Width = CompactWidth;
            Left = rightEdge - CompactWidth;
        }
        else
        {
            CompactModePanel.Visibility = Visibility.Collapsed;
            FullModePanel.Visibility = Visibility.Visible;
            Width = _lastExpandedWidth;
            Left = Math.Max(SystemParameters.WorkArea.Left, rightEdge - _lastExpandedWidth);
        }
    }

    #endregion

    #region 검색 / 종류 필터

    private bool FilterItem(object obj)
        => obj is ShelfItem item
           && (_typeFilter == "all" || item.TypeKey == _typeFilter)
           && item.Matches(SearchBox.Text);

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshFilter();

    private void FilterChip_Checked(object sender, RoutedEventArgs e)
    {
        _typeFilter = (sender as RadioButton)?.Tag as string ?? "all";
        RefreshFilter();
    }

    private void RefreshFilter()
    {
        if (_view is null) return; // InitializeComponent 중 초기 이벤트 방어
        _view.Refresh();
        UpdateShelfState();
    }

    /// <summary>현재 필터를 통과해 화면에 보이는 항목들(드래그·ZIP·모으기 대상).</summary>
    private List<ShelfItem> GetVisibleItems() => _view.Cast<ShelfItem>().ToList();

    /// <summary>일괄 작업 대상: 체크한 항목이 있으면 그것만, 없으면 화면에 보이는 전체.</summary>
    private List<ShelfItem> GetTargetItems()
    {
        var visible = GetVisibleItems();
        var selected = visible.Where(i => i.IsSelected).ToList();
        return selected.Count > 0 ? selected : visible;
    }

    #endregion

    #region 다중 선택 / 테마

    private void ItemCheck_Changed(object sender, RoutedEventArgs e) => UpdateShelfState();

    /// <summary>선택이 하나라도 있으면 모두 해제, 없으면 보이는 항목 전체 선택.</summary>
    private void SelectAllButton_Click(object sender, RoutedEventArgs e)
    {
        bool select = !_items.Any(i => i.IsSelected);
        foreach (var item in _items) item.IsSelected = select && _view.Contains(item);
        UpdateShelfState();
    }

    private void HelpButton_Click(object sender, RoutedEventArgs e) => GuideOverlay.Visibility = Visibility.Visible;

    private void GuideStartButton_Click(object sender, RoutedEventArgs e)
    {
        GuideOverlay.Visibility = Visibility.Collapsed;
        try { File.WriteAllText(GuideDoneFile, "1"); } catch { /* 저장 실패 시 다음 실행에 다시 보일 뿐 */ }
    }

    private void LangButton_Click(object sender, RoutedEventArgs e) => Loc.Toggle();

    /// <summary>언어가 바뀌면 코드로 채우는 문구(개수·카드 라벨·버튼 상태)를 다시 그린다.</summary>
    private void ApplyLanguage()
    {
        LangButton.Content = Loc.IsKorean ? "한" : "EN";
        foreach (var item in _items) item.RefreshLanguage();
        UpdateShelfState();
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ThemeService.Toggle();
        ThemeButton.Content = ThemeService.IsDark ? "☀" : "🌙";
    }

    #endregion

    #region 담기 ① 외부에서 드래그해 담기

    private void Window_PreviewDragEnter(object sender, DragEventArgs e)
    {
        if (_isInternalDrag)
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        if (_isCompactMode && CanAcceptDrop(e.Data)) SetCompactMode(false); // 드래그가 들어오면 자동 펼침
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        bool accept = !_isInternalDrag && CanAcceptDrop(e.Data);
        e.Effects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.Visibility = accept ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (_isInternalDrag) return;

        int added = 0;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            added = AddPathsToShelf(paths);
        }
        else if (e.Data.GetData(DataFormats.UnicodeText) is string text && !string.IsNullOrWhiteSpace(text))
        {
            AddTextSnippetToShelf(text);
            added = 1;
        }

        if (added > 0)
        {
            await SaveAsync();
            ShowBanner(Loc.T("b_added_n", added));
        }
    }

    private static bool CanAcceptDrop(IDataObject data)
        => data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DataFormats.UnicodeText);

    #endregion

    #region 담기 ② 파일 선택 / 클립보드

    private async void AddFileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Loc.T("dlg_pick"), Multiselect = true, Filter = Loc.T("dlg_filter") };
        if (dialog.ShowDialog(this) != true) return;

        int added = AddPathsToShelf(dialog.FileNames);
        if (added > 0)
        {
            await SaveAsync();
            ShowBanner(Loc.T("b_added_files", added));
        }
        else
        {
            ShowBanner(Loc.T("b_dup"));
        }
    }

    private async void PasteClipboardButton_Click(object sender, RoutedEventArgs e) => await PasteFromClipboardAsync();

    /// <summary>Ctrl+V: 검색창에 입력 중일 때는 일반 붙여넣기를 방해하지 않는다.</summary>
    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox)
        {
            e.Handled = true;
            await PasteFromClipboardAsync();
        }
    }

    /// <summary>클립보드의 파일 → 이미지 → 텍스트 순으로 선반에 담는다.</summary>
    private async Task PasteFromClipboardAsync()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                int added = AddPathsToShelf(Clipboard.GetFileDropList().Cast<string>());
                if (added > 0) await SaveAsync();
                ShowBanner(added > 0 ? Loc.T("b_clip_files", added) : Loc.T("b_clip_files_dup"));
                return;
            }

            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } img)
            {
                AddPathsToShelf([_fileActionService.SaveBitmapSourceAsTempPng(img)]);
                await SaveAsync();
                ShowBanner(Loc.T("b_clip_img"));
                return;
            }

            if (Clipboard.ContainsText() && Clipboard.GetText() is { } text && !string.IsNullOrWhiteSpace(text))
            {
                AddTextSnippetToShelf(text);
                await SaveAsync();
                ShowBanner(Loc.T("b_clip_text"));
                return;
            }

            ShowBanner(Loc.T("b_clip_empty"), isError: true);
        }
        catch (Exception ex)
        {
            ShowBanner(Loc.T("b_clip_fail", ex.Message), isError: true);
        }
    }

    #endregion

    #region 담기 공통 로직

    /// <summary>경로들을 선반 맨 앞에 추가한다(중복 경로 제외). 추가된 개수를 돌려준다.</summary>
    private int AddPathsToShelf(IEnumerable<string> paths)
    {
        int added = 0;
        foreach (var rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) continue;
            if (_items.Any(i => string.Equals(i.FilePath, rawPath, StringComparison.OrdinalIgnoreCase))) continue;

            ShelfItem item;
            if (File.Exists(rawPath))
            {
                var info = new FileInfo(rawPath);
                item = new ShelfItem { Kind = ShelfItemKind.File, Title = info.Name, FilePath = info.FullName, SizeBytes = info.Length };
            }
            else if (Directory.Exists(rawPath))
            {
                var dir = new DirectoryInfo(rawPath);
                item = new ShelfItem { Kind = ShelfItemKind.Folder, Title = dir.Name, FilePath = dir.FullName };
            }
            else
            {
                continue;
            }

            _items.Insert(0, item);
            _ = LoadThumbnailForItemAsync(item);
            added++;
        }

        return added;
    }

    private void AddTextSnippetToShelf(string text)
    {
        var firstLine = text.Trim().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? Loc.T("f_text");
        _items.Insert(0, new ShelfItem
        {
            Kind = ShelfItemKind.Text,
            Title = firstLine.Length > 40 ? firstLine[..40] + "…" : firstLine,
            TextContent = text
        });
    }

    private async Task LoadThumbnailForItemAsync(ShelfItem item)
    {
        if (item.Kind != ShelfItemKind.File || item.IsMissing) return;
        var thumb = await ThumbnailService.LoadThumbnailAsync(item.FilePath);
        if (thumb is not null) item.Thumbnail = thumb;
    }

    #endregion

    #region 꺼내기 ① 카드 드래그 아웃 / 더블클릭

    private void ShelfItemCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (sender is not FrameworkElement { DataContext: ShelfItem item }) return;

        if (e.ClickCount == 2)
        {
            OpenOrCopyItem(item);
            e.Handled = true;
            return;
        }

        _dragStartPoint = e.GetPosition(this);
        _dragCandidateItem = item;
        _isDragAllCandidate = false;
    }

    private void ShelfItemCard_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidateItem is null) return;
        if (!ExceededDragThreshold(e)) return;

        var item = _dragCandidateItem;
        _dragCandidateItem = null;
        StartExternalDragForItems([item]);
    }

    private void ShelfItemCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => _dragCandidateItem = null;

    /// <summary>더블클릭: 텍스트는 클립보드로 복사, 파일은 탐색기에서 선택, 폴더는 열기.</summary>
    private void OpenOrCopyItem(ShelfItem item)
    {
        if (item.Kind == ShelfItemKind.Text)
        {
            if (!string.IsNullOrEmpty(item.TextContent))
            {
                Clipboard.SetText(item.TextContent);
                ShowBanner(Loc.T("b_text_copied"));
            }
            return;
        }

        item.RefreshExistence();
        if (item.IsMissing || string.IsNullOrWhiteSpace(item.FilePath))
        {
            ShowBanner(Loc.T("b_missing"), isError: true);
            return;
        }

        try
        {
            var args = item.Kind == ShelfItemKind.File ? $"/select,\"{item.FilePath}\"" : $"\"{item.FilePath}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowBanner(Loc.T("b_open_fail", ex.Message), isError: true);
        }
    }

    #endregion

    #region 꺼내기 ② 전체 한 번에 드래그

    private void DragAllHandle_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(this);
        _isDragAllCandidate = true;
        _dragCandidateItem = null;
    }

    private void DragAllHandle_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !_isDragAllCandidate) return;
        if (!ExceededDragThreshold(e)) return;

        _isDragAllCandidate = false;
        StartExternalDragForItems(GetTargetItems());
    }

    #endregion

    #region 드래그 공통

    private bool ExceededDragThreshold(MouseEventArgs e)
    {
        var diff = e.GetPosition(this) - _dragStartPoint;
        return Math.Abs(diff.X) >= SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(diff.Y) >= SystemParameters.MinimumVerticalDragDistance;
    }

    /// <summary>파일/폴더는 FileDrop, 텍스트 1개는 UnicodeText 로 외부 앱에 끌어낸다.</summary>
    private void StartExternalDragForItems(IReadOnlyList<ShelfItem> items)
    {
        var filePaths = items.Where(i => i.IsUsablePath()).Select(i => i.FilePath!).ToArray();

        DataObject? data = null;
        if (filePaths.Length > 0)
            data = new DataObject(DataFormats.FileDrop, filePaths);
        else if (items.Count == 1 && items[0].Kind == ShelfItemKind.Text && !string.IsNullOrEmpty(items[0].TextContent))
            data = new DataObject(DataFormats.UnicodeText, items[0].TextContent!);

        if (data is null)
        {
            ShowBanner(Loc.T("b_nothing_drag"), isError: true);
            return;
        }

        try
        {
            _isInternalDrag = true;
            // Copy 만 허용: Move 를 허용하면 탐색기에서 원본이 이동·삭제될 수 있다.
            DragDrop.DoDragDrop(this, data, DragDropEffects.Copy);
        }
        finally
        {
            _isInternalDrag = false;
        }
    }

    /// <summary>클릭한 곳이 카드 안의 버튼(고정/삭제)인지 — 버튼 클릭은 드래그로 취급하지 않는다.</summary>
    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is System.Windows.Controls.Primitives.ButtonBase) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    #endregion

    #region 항목 고정 / 제거

    private async void PinItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ShelfItem item }) return;
        item.IsPinned = !item.IsPinned;
        await SaveAsync();
    }

    private async void RemoveItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ShelfItem item }) return;
        RemoveItems([item]);
        await SaveAsync();
    }

    /// <summary>선반에서 빼고, 임시 클립보드 PNG 였다면 디스크에서도 지운다.</summary>
    private void RemoveItems(IEnumerable<ShelfItem> items)
    {
        foreach (var item in items)
        {
            _items.Remove(item);
            _fileActionService.DeleteIfTempClip(item);
        }
    }

    #endregion

    #region 하단 일괄 작업 (ZIP · 폴더로 모으기 · 비우기)

    private async void ZipButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.T("zip_title"),
            FileName = Loc.T("zip_name", DateTime.Now.ToString("yyyyMMdd_HHmm")),
            Filter = Loc.T("zip_filter")
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            ZipButton.IsEnabled = false;
            ShowBanner(Loc.T("b_zipping"));
            var count = await _fileActionService.CreateZipArchiveAsync(GetTargetItems(), dialog.FileName);
            ShowBanner(Loc.T("b_zip_done", count, Path.GetFileName(dialog.FileName)));
        }
        catch (Exception ex)
        {
            ShowBanner(Loc.T("b_zip_fail", ex.Message), isError: true);
        }
        finally
        {
            UpdateShelfState();
        }
    }

    private async void GatherButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Loc.T("folder_title") };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            GatherButton.IsEnabled = false;
            ShowBanner(Loc.T("b_copying"));
            var (succeeded, skipped) = await _fileActionService.CopyToFolderAsync(GetTargetItems(), dialog.FolderName);
            ShowBanner(skipped > 0
                ? Loc.T("b_copy_skip", succeeded, skipped)
                : Loc.T("b_copy_done", succeeded));
        }
        catch (Exception ex)
        {
            ShowBanner(Loc.T("b_copy_fail", ex.Message), isError: true);
        }
        finally
        {
            UpdateShelfState();
        }
    }

    /// <summary>고정(📌)되지 않은 항목만 비운다.</summary>
    private async void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        // 선택이 있으면 선택 항목만(고정 여부 무관), 없으면 고정되지 않은 항목 전체
        var toRemove = _items.Any(i => i.IsSelected)
            ? _items.Where(i => i.IsSelected).ToList()
            : _items.Where(i => !i.IsPinned).ToList();
        if (toRemove.Count == 0)
        {
            ShowBanner(Loc.T("b_only_pinned"));
            return;
        }

        RemoveItems(toRemove);
        await SaveAsync();
        ShowBanner(Loc.T("b_cleared", toRemove.Count));
    }

    #endregion
}
