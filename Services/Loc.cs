using System.IO;
using System.Globalization;
using System.Windows;

namespace Dropperch.Services;

/// <summary>
/// 한국어/영어 문자열 표와 전환. XAML 은 {DynamicResource L_키} 로, 코드는 Loc.T("키") 로 읽는다.
/// 선택값은 %LocalAppData%\Dropperch\lang.txt 에 저장하고, 없으면 윈도우 표시 언어를 따른다.
/// </summary>
public static class Loc
{
    private static readonly string SettingFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dropperch", "lang.txt");

    // 키 → (한국어, English)
    private static readonly Dictionary<string, (string Ko, string En)> Table = new()
    {
        ["app_name"] = ("드롭퍼치", "Dropperch"),
        ["expand"] = ("◀ 펼치기", "◀ Expand"),
        ["expand_tip"] = ("선반 펼치기", "Expand the shelf"),
        ["compact_drop"] = ("여기에\n드롭", "Drop\nhere"),
        ["compact_dragtip"] = ("잡아서 다른 창으로 전체 드래그", "Grab to drag everything to another window"),
        ["compact_drag"] = ("전체\n드래그", "Drag\nall"),
        ["help_tip"] = ("사용법 보기", "How to use"),
        ["theme_tip"] = ("다크/라이트 테마 전환", "Switch dark / light theme"),
        ["lang_tip"] = ("언어 변경 (한국어 / English)", "Language (한국어 / English)"),
        ["top_tip"] = ("항상 위에 고정 — 다른 창 위에 선반이 계속 보여요", "Always on top — the shelf stays above other windows"),
        ["dock_tip"] = ("선반을 화면 오른쪽 가운데로 되돌려요", "Move the shelf back to the middle of the right screen edge"),
        ["compact_tip"] = ("좁은 미니 바구니로 접기 — 파일을 끌어오면 자동으로 펼쳐져요", "Collapse to a narrow mini bar — it expands automatically when you drag files in"),
        ["min_tip"] = ("최소화", "Minimize"),
        ["close_tip"] = ("닫기 — 종료되지 않고 트레이로 숨어요 (완전 종료는 트레이 아이콘 우클릭)", "Close — hides to the tray instead of quitting (right-click the tray icon to exit)"),
        ["add_btn"] = ("＋ 파일 찾아 담기", "＋ Browse files"),
        ["add_tip"] = ("탐색기에서 파일을 골라 선반에 담아요", "Pick files in Explorer and put them on the shelf"),
        ["clip_tip"] = ("클립보드 내용을 선반에 담기 (Ctrl+V)", "Put the clipboard contents on the shelf (Ctrl+V)"),
        ["clip_btn"] = ("📋 클립보드 담기", "📋 Paste clipboard"),
        ["search_hint"] = ("이름·내용 검색", "Search name / content"),
        ["sel_all"] = ("☑ 전체", "☑ All"),
        ["sel_none"] = ("☐ 해제", "☐ None"),
        ["f_all"] = ("전체", "All"),
        ["f_file"] = ("파일", "Files"),
        ["f_image"] = ("이미지", "Images"),
        ["f_folder"] = ("폴더", "Folders"),
        ["f_text"] = ("텍스트", "Text"),
        ["empty_title"] = ("선반이 비어 있어요", "The shelf is empty"),
        ["empty_steps"] = ("①  파일·폴더·텍스트를 여기로 끌어다 놓기\n     (스크린샷은 복사 후 Ctrl+V)\n②  원래 하던 작업 창으로 이동하기\n③  선반 카드를 원하는 창에 끌어서 꺼내기", "①  Drag files, folders or text here\n     (for screenshots: copy, then Ctrl+V)\n②  Go back to the window you were working in\n③  Drag a card out to wherever you need it"),
        ["empty_help"] = ("사용법 다시 보기: 위쪽 ❓ 버튼", "See the guide again: the ❓ button above"),
        ["card_tip"] = ("끌어서 다른 창에 놓기 · 더블클릭으로 열기", "Drag to another window · double-click to open"),
        ["sel_tip"] = ("선택 (선택한 항목만 드래그·ZIP·모으기)", "Select (drag / ZIP / copy then apply only to selected cards)"),
        ["rm_tip"] = ("선반에서 빼기", "Remove from the shelf"),
        ["drop_overlay"] = ("놓으면 선반에 담겨요", "Drop to add to the shelf"),
        ["handle_tip"] = ("이 줄을 마우스로 잡아서 탐색기·메일·메신저에 끌어다 놓으면 파일이 한 번에 복사돼요", "Grab this bar and drop it into Explorer, mail or a messenger to copy all the files at once"),
        ["zip_btn"] = ("🗜️ ZIP으로 묶기", "🗜️ Make ZIP"),
        ["zip_tip"] = ("선반의 파일을 ZIP 파일 하나로 압축해요", "Compress the shelf files into a single ZIP file"),
        ["copy_btn"] = ("📂 폴더로 복사", "📂 Copy to folder"),
        ["copy_tip"] = ("선반의 파일을 고른 폴더에 복사해요 (원본은 그대로)", "Copy the shelf files into a folder you choose (originals stay put)"),
        ["clear_btn"] = ("비우기", "Clear"),
        ["clear_tip"] = ("고정(📌)하지 않은 항목을 모두 빼요 (카드를 선택했다면 선택한 것만)", "Remove every item that is not pinned (📌) — only the selected cards if you selected some"),
        ["guide_title"] = ("드롭퍼치란?", "What is Dropperch?"),
        ["guide_intro"] = ("창 사이를 오갈 때 파일·이미지·텍스트를 잠깐 올려두는 임시 보관함이에요. 항상 화면 오른쪽에 떠 있어요.", "A temporary holding area for files, images and text while you move between windows. It stays on the right side of your screen."),
        ["g1"] = ("1  담기", "1  Add"),
        ["g1_text"] = ("탐색기·브라우저에서 끌어다 놓기, 또는 복사 후 Ctrl+V. 스크린샷도 바로 파일이 돼요.", "Drag from Explorer or a browser, or copy and press Ctrl+V. Screenshots become files right away."),
        ["g2"] = ("2  이동", "2  Move"),
        ["g2_text"] = ("원래 하던 창으로 가세요. 선반은 다른 창 위에 계속 떠 있어요.", "Go back to your other window. The shelf stays on top of it."),
        ["g3"] = ("3  꺼내기", "3  Take out"),
        ["g3_text"] = ("카드를 끌어서 메일·메신저·폴더에 놓으세요. 맨 아래 핸들은 전부 한 번에, 체크한 카드는 그것만 꺼내요.", "Drag a card into mail, a messenger or a folder. The bottom handle takes everything at once; checked cards take only those."),
        ["guide_note"] = ("💡 선반은 파일을 복사하지 않고 위치만 기억해요. 원본을 지우면 카드에 \"원본을 찾을 수 없음\"이 떠요.", "💡 The shelf does not copy files — it only remembers where they are. If you delete the original, the card shows \"Original not found\"."),
        ["guide_start"] = ("시작하기", "Got it"),
        ["count_fmt"] = ("{0}개", "{0}"),
        ["handle_sel"] = ("✋ 선택한 {0}개를 잡고 다른 창으로 끌기", "✋ Grab the {0} selected and drag to another window"),
        ["handle_all"] = ("✋ 여기를 잡고 다른 창으로 끌기 ({0}개)", "✋ Grab here and drag to another window ({0})"),
        ["clear_sel"] = ("선택 삭제", "Remove selected"),
        ["b_hotkey"] = ("{0} 는 다른 프로그램이 쓰고 있어 단축키를 쓸 수 없어요. (트레이 아이콘은 사용 가능)", "{0} is already used by another program, so the hotkey is unavailable. (The tray icon still works.)"),
        ["b_added_n"] = ("{0}개 항목을 선반에 담았어요.", "Added {0} item(s) to the shelf."),
        ["dlg_pick"] = ("선반에 담을 파일 선택", "Choose files to add to the shelf"),
        ["dlg_filter"] = ("모든 파일 (*.*)|*.*", "All files (*.*)|*.*"),
        ["b_added_files"] = ("{0}개 파일을 선반에 담았어요.", "Added {0} file(s) to the shelf."),
        ["b_dup"] = ("이미 선반에 있는 파일이에요.", "Those files are already on the shelf."),
        ["b_clip_files"] = ("클립보드 파일 {0}개를 선반에 담았어요.", "Added {0} clipboard file(s) to the shelf."),
        ["b_clip_files_dup"] = ("클립보드 파일이 이미 선반에 있어요.", "The clipboard files are already on the shelf."),
        ["b_clip_img"] = ("클립보드 이미지를 PNG 파일로 선반에 담았어요.", "Saved the clipboard image as a PNG and added it to the shelf."),
        ["b_clip_text"] = ("클립보드 텍스트를 선반에 담았어요.", "Added the clipboard text to the shelf."),
        ["b_clip_empty"] = ("클립보드가 비어 있거나 담을 수 있는 형식이 아니에요.", "The clipboard is empty or has an unsupported format."),
        ["b_clip_fail"] = ("클립보드 읽기 실패: {0}", "Could not read the clipboard: {0}"),
        ["b_text_copied"] = ("텍스트를 클립보드에 복사했어요.", "Copied the text to the clipboard."),
        ["b_missing"] = ("원본 파일이나 폴더를 찾을 수 없어요.", "The original file or folder could not be found."),
        ["b_open_fail"] = ("열기 실패: {0}", "Could not open: {0}"),
        ["b_nothing_drag"] = ("끌어다 놓을 수 있는 유효한 파일이 없어요.", "There are no valid files to drag."),
        ["zip_title"] = ("선반 파일을 ZIP으로 묶어 저장", "Save the shelf files as a ZIP"),
        ["zip_name"] = ("드롭퍼치_모음_{0}.zip", "Dropperch_files_{0}.zip"),
        ["zip_filter"] = ("ZIP 압축 파일 (*.zip)|*.zip", "ZIP archive (*.zip)|*.zip"),
        ["b_zipping"] = ("ZIP 파일로 묶는 중...", "Creating the ZIP..."),
        ["b_zip_done"] = ("{0}개 항목을 ZIP으로 저장했어요: {1}", "Saved {0} item(s) to ZIP: {1}"),
        ["b_zip_fail"] = ("ZIP 저장 실패: {0}", "ZIP failed: {0}"),
        ["folder_title"] = ("선반 파일을 복사해 모을 폴더 선택", "Choose a folder to copy the shelf files into"),
        ["b_copying"] = ("선택한 폴더로 파일을 모으는 중...", "Copying files to the chosen folder..."),
        ["b_copy_skip"] = ("{0}개 복사 완료 ({1}개 건너뜀)", "Copied {0} ({1} skipped)"),
        ["b_copy_done"] = ("{0}개 항목을 폴더로 복사했어요.", "Copied {0} item(s) to the folder."),
        ["b_copy_fail"] = ("폴더 모으기 실패: {0}", "Copy failed: {0}"),
        ["b_only_pinned"] = ("고정(📌)된 항목만 남아 있어요.", "Only pinned (📌) items are left."),
        ["b_cleared"] = ("{0}개 항목을 비웠어요.", "Removed {0} item(s)."),
        ["tray_auto"] = ("윈도우 시작 시 자동 실행", "Start with Windows"),
        ["tray_toggle"] = ("선반 열기 / 숨기기 ({0})", "Show / hide the shelf ({0})"),
        ["tray_exit"] = ("종료", "Exit"),
        ["tray_hint"] = ("트레이에서 계속 실행 중이에요. 아이콘을 누르면 다시 열려요.", "Still running in the tray. Click the icon to open it again."),
        ["shot_prefix"] = ("스크린샷_", "Screenshot_"),
        ["pin_off"] = ("고정 해제", "Unpin"),
        ["pin_on"] = ("선반에 고정 (비우기 시 유지)", "Pin to the shelf (kept when clearing)"),
        ["age_now"] = ("방금 전", "just now"),
        ["age_m"] = ("{0}분 전", "{0} min ago"),
        ["age_h"] = ("{0}시간 전", "{0} h ago"),
        ["age_d"] = ("{0}일 전", "{0} d ago"),
        ["missing"] = ("원본을 찾을 수 없음", "Original not found"),
        ["chars"] = ("{0:N0}자", "{0:N0} chars"),
    };

    public static bool IsKorean { get; private set; } = true;

    /// <summary>언어가 바뀌면 발생한다(화면·트레이 문구를 다시 채우는 용도).</summary>
    public static event Action? Changed;

    /// <summary>저장된 언어(없으면 시스템 언어)를 읽어 적용한다(시작 시 1회).</summary>
    public static void LoadSaved()
    {
        var ko = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko";
        try
        {
            if (File.Exists(SettingFile)) ko = File.ReadAllText(SettingFile).Trim() != "en";
        }
        catch { /* 읽기 실패 시 시스템 언어 */ }
        Apply(ko, save: false);
    }

    public static void Toggle() => Apply(!IsKorean, save: true);

    /// <summary>현재 언어의 문자열. {0} 자리표시자는 string.Format 으로 채운다.</summary>
    public static string T(string key, params object[] args)
    {
        var s = Table.TryGetValue(key, out var v) ? (IsKorean ? v.Ko : v.En) : key;
        return args.Length == 0 ? s : string.Format(s, args);
    }

    private static void Apply(bool korean, bool save)
    {
        IsKorean = korean;
        // XAML 의 DynamicResource 가 따라 바뀌도록 리소스에 L_키 로 넣는다.
        foreach (var (key, (ko, en)) in Table)
            Application.Current.Resources["L_" + key] = korean ? ko : en;
        if (save)
        {
            try { File.WriteAllText(SettingFile, korean ? "ko" : "en"); } catch { }
        }
        Changed?.Invoke();
    }
}
