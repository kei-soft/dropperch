using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace Dropperch;

/// <summary>
/// 앱 진입점. 단일 실행을 보장하고(두 번째 실행은 기존 선반을 불러낸 뒤 종료),
/// "--tray" 인자(자동 실행)로 시작하면 창을 띄우지 않고 트레이에서 대기한다.
/// </summary>
public partial class App : Application
{
    /// <summary>자동 실행 시 창 없이 트레이로만 시작하게 하는 인자.</summary>
    public const string TrayArg = "--tray";

    private const string MutexName = @"Local\Dropperch.SingleInstance";
    private const string ShowEventName = @"Local\Dropperch.ShowEvent";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, MutexName, out bool isFirst);
        if (!isFirst)
        {
            // 이미 실행 중: 기존 인스턴스에 "창 보여줘" 신호만 보내고 끝낸다.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown();
            return;
        }

        MigrateDataFolder();

        var window = new MainWindow();
        new WindowInteropHelper(window).EnsureHandle(); // 숨긴 채로도 단축키·트레이를 등록하려면 HWND 가 필요

        if (!e.Args.Contains(TrayArg)) window.Show();

        // 두 번째 실행의 신호를 기다렸다가 창을 띄운다.
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        new Thread(() =>
        {
            while (_showEvent.WaitOne()) Dispatcher.Invoke(window.ShowShelf);
        }) { IsBackground = true }.Start();
    }

    /// <summary>이전 이름(드롭선반)의 데이터 폴더가 있으면 새 폴더로 한 번 옮긴다.</summary>
    private static void MigrateDataFolder()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var oldDir = System.IO.Path.Combine(root, "DropShelf");
        var newDir = System.IO.Path.Combine(root, "Dropperch");
        try { if (System.IO.Directory.Exists(oldDir) && !System.IO.Directory.Exists(newDir)) {
                System.IO.Directory.Move(oldDir, newDir);
                // 클립보드 이미지 등 저장된 절대 경로도 새 폴더를 가리키게 고친다.
                var json = System.IO.Path.Combine(newDir, "shelf.json");
                if (System.IO.File.Exists(json))
                    System.IO.File.WriteAllText(json, System.IO.File.ReadAllText(json).Replace(@"\\DropShelf\\", @"\\Dropperch\\"));
            } }
        catch { /* ponytail: 사용 중이면 이전 생략하고 새 폴더로 시작 */ }
    }
}
