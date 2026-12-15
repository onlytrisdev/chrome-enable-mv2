using System.Globalization;

namespace Mv2Enabler_Gui;

internal static class LocalizationService
{
    private const string Vietnamese = "vi";
    private const string English = "en";
    private const string Russian = "ru";
    private const string SimplifiedChinese = "zh-CN";
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ChromeMv2Launcher",
        "language.txt");

    internal static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Translations =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            [Vietnamese] = new Dictionary<string, string>
            {
                ["SessionNoChrome"] = "Lúc quét: Chrome chưa chạy.",
                ["SessionPatched"] = "Lúc quét: đã xác minh MV2 trong phiên Chrome.",
                ["SessionUnpatched"] = "Lúc quét: Chrome đang chạy bình thường, chưa áp dụng patch MV2.",
                ["SessionPartial"] = "Lúc quét: phiên Chrome chỉ có một phần patch. Hãy đóng Chrome và thử lại.",
                ["SessionUnknown"] = "Không xác minh được phiên Chrome. Hãy kiểm tra thư mục dữ liệu và quét lại.",
                ["Unclassified"] = "{0} mục thiếu phiên bản manifest, không tính vào tổng MV2.",
                ["ProfilesHeader"] = "Hồ sơ Chrome và MV2",
                ["ProfileAutomatic"] = "Để Chrome chọn",
                ["ScanProfiles"] = "Quét lại",
                ["CopyReport"] = "Sao chép báo cáo",
                ["ProfileAutoHint"] = "Chrome chọn hồ sơ khi mở. Launcher kiểm tra tất cả hồ sơ khi khôi phục. Dữ liệu bên dưới chỉ phản ánh trạng thái đã lưu, không xác nhận tiện ích đang chạy.",
                ["ProfileSelectedHint"] = "Mở Chrome, tạo lối tắt và khôi phục chỉ cho hồ sơ đã chọn. Dữ liệu đã lưu không xác nhận tiện ích đang chạy.",
                ["ProfileReading"] = "Đang đọc hồ sơ…",
                ["ProfileIncomplete"] = "Dữ liệu chưa đầy đủ. Hãy kiểm tra thư mục hồ sơ và quét lại.",
                ["ProfileUnavailable"] = "Không đọc được đầy đủ",
                ["ProfileCount"] = "{0} hồ sơ · {1} mục MV2 đã ghi nhận",
                ["Mv2Count"] = "{0} mục MV2",
                ["Mv2NoRecordedBlock"] = "Không thấy lý do vô hiệu hóa",
                ["Mv2ManifestOnly"] = "Bị tắt do phiên bản manifest",
                ["Mv2MultipleReasons"] = "Bị tắt do manifest và lý do khác",
                ["Mv2OtherDisabled"] = "Bị tắt vì lý do khác",
                ["Mv2Unknown"] = "Chưa xác định",
                ["ReportHint"] = "Báo cáo chỉ gồm phiên bản, trạng thái và số lượng. Không có tên hồ sơ, tiện ích, ID, URL hay đường dẫn.",
                ["ReportCopied"] = "Đã sao chép báo cáo ẩn danh.",
                ["ReportFailed"] = "Không thể sao chép báo cáo. Vui lòng thử lại.",
                ["LanguageLabel"] = "Ngôn ngữ",
                ["HeroTitle"] = "Giữ Manifest V2 hoạt động",
                ["HeroSubtitle"] = "Tự kiểm tra Chrome, khôi phục extension MV2 đã cài và áp dụng patch an toàn trong RAM.",
                ["CheckingChrome"] = "Đang kiểm tra Chrome…",
                ["VersionPlaceholder"] = "Phiên bản: —",
                ["Version"] = "Phiên bản: {0}",
                ["FindingChrome"] = "Đang tìm chrome.exe…",
                ["BrowserStatus"] = "Trạng thái trình duyệt",
                ["LaunchOptions"] = "Cách mở",
                ["OpenExtensions"] = "Mở trang quản lý tiện ích",
                ["LaunchButton"] = "Mở Chrome với Manifest V2",
                ["Refresh"] = "Kiểm tra lại",
                ["Hint"] = "Extension chỉ cần cài một lần. Launcher tự đóng sau khi mở Chrome thành công.",
                ["TechnicalDetails"] = "Chi tiết kỹ thuật",
                ["NoAnalysis"] = "Chưa có dữ liệu phân tích.",
                ["AnalyzingSemantic"] = "Đang phân tích semantic signature…",
                ["Ready"] = "Sẵn sàng — tìm thấy patch target an toàn",
                ["ReadyCached"] = "Sẵn sàng — cache đã xác minh ({0} ms)",
                ["ReadyAutomatic"] = "Sẵn sàng — tự tìm offset ({0} ms)",
                ["NoSafeTarget"] = "Không tìm thấy patch target an toàn",
                ["CannotOpenChrome"] = "Không thể mở Chrome",
                ["UnsupportedChrome"] = "Phiên bản Chrome này không khớp semantic signature. Công cụ đã dừng an toàn và không thay đổi gì.",
                ["CannotAnalyze"] = "Không thể phân tích Chrome",
                ["AnalysisError"] = "Lỗi phân tích",
                ["LaunchSuccessTitle"] = "Chrome đã được mở với Manifest V2",
                ["LaunchSuccess"] = "Patch RAM đã được xác minh trên PID {0}.",
                ["LaunchSuccessWithRepair"] = "Patch RAM đã được xác minh trên PID {0}. Đã tự khôi phục {1} extension MV2.",
                ["ChromeRunning"] = "Chrome đang chạy ({0} tiến trình)",
                ["ChromeClosed"] = "Chrome đã đóng — có thể launch",
                ["CloseChrome"] = "Hãy đóng hoàn toàn mọi cửa sổ Chrome. Nút Launch sẽ tự bật lại sau vài giây.",
                ["CreateShortcut"] = "Tạo lối tắt một chạm",
                ["ShortcutCreated"] = "Đã tạo lối tắt",
                ["ShortcutError"] = "Không thể tạo lối tắt",
                ["OpenChromeNormally"] = "Mở Chrome bình thường",
                ["NormalChromeOpened"] = "Đã mở Chrome bình thường",
                ["NormalChromeHint"] = "Phiên Chrome này không được áp dụng patch MV2.",
                ["AutoLaunchUnavailable"] = "Chưa thể mở Chrome với MV2",
                ["CheckUpdates"] = "Kiểm tra cập nhật",
                ["CheckingUpdates"] = "Đang kiểm tra bản mới…",
                ["UpToDate"] = "Ứng dụng đã là bản mới nhất.",
                ["UpdateAvailable"] = "Có bản {0} mới.",
                ["ReviewUpdateBeforeLaunch"] = "Có bản launcher mới. Chọn Cài bản mới để cập nhật, hoặc mở Chrome thủ công bằng nút launch.",
                ["InstallUpdate"] = "Cài bản mới",
                ["InstallingUpdate"] = "Đang tải và cài bản {0}…",
                ["UpdateCheckFailed"] = "Không thể kiểm tra cập nhật: {0}",
                ["UpdateInstallFailed"] = "Không thể cài cập nhật: {0}",
                ["SettingsSaveFailed"] = "Không thể lưu cài đặt",
                ["RestartUnpatched"] = "Đóng và mở lại Chrome chưa vá (dữ liệu chưa lưu có thể bị mất)",
                ["CloseSessionDialogTitle"] = "Đóng phiên Chrome đang chạy?",
                ["CloseSessionDialogContent"] = "Tất cả các cửa sổ thuộc phiên Chrome này sẽ bị đóng. Mọi dữ liệu chưa lưu có thể bị mất. Bạn có muốn tiếp tục không?",
                ["CloseSessionConfirm"] = "Đóng và mở lại",
                ["Cancel"] = "Hủy",
                ["ForceCloseDialogTitle"] = "Bắt buộc đóng Chrome?",
                ["ForceCloseDialogContent"] = "Chrome vẫn đang chạy và không thể đóng bình thường. Buộc đóng sẽ làm mất ngay lập tức các dữ liệu chưa lưu. Bạn có muốn buộc đóng tất cả cửa sổ tương ứng không?",
                ["ForceCloseConfirm"] = "Buộc đóng",
                ["CannotRestartRunningChrome"] = "Chrome đang chạy và không thể khởi động lại an toàn. Phát hiện phiên khác, profile khác hoặc tiến trình không liên quan. Vui lòng đóng Chrome thủ công.",
                ["CloseChromeFailed"] = "Không thể đóng phiên Chrome đang chạy. Vui lòng đóng tất cả cửa sổ Chrome thủ công."
            },
            [English] = new Dictionary<string, string>
            {
                ["SessionNoChrome"] = "At scan: Chrome was closed.",
                ["SessionPatched"] = "At scan: MV2 patch verified in the Chrome session.",
                ["SessionUnpatched"] = "At scan: Chrome was running without the MV2 patch.",
                ["SessionPartial"] = "At scan: partial patch. Close Chrome and try again.",
                ["SessionUnknown"] = "Session not verified. Check the user data folder and rescan.",
                ["Unclassified"] = "No manifest version for {0} entries; excluded from MV2 totals.",
                ["ProfilesHeader"] = "Chrome profiles and MV2",
                ["ProfileAutomatic"] = "Let Chrome choose",
                ["ScanProfiles"] = "Rescan",
                ["CopyReport"] = "Copy report",
                ["ProfileAutoHint"] = "Chrome chooses the profile. Recovery checks all profiles. Saved settings below do not prove an extension is running.",
                ["ProfileSelectedHint"] = "Launch, shortcut and recovery use the selected profile only. Saved settings do not prove an extension is running.",
                ["ProfileReading"] = "Reading profiles…",
                ["ProfileIncomplete"] = "Some data is unavailable. Check the profile folder and rescan.",
                ["ProfileUnavailable"] = "Incomplete data",
                ["ProfileCount"] = "Profiles: {0} · Recorded MV2 entries: {1}",
                ["Mv2Count"] = "MV2 entries: {0}",
                ["Mv2NoRecordedBlock"] = "No recorded disable reason",
                ["Mv2ManifestOnly"] = "Disabled by manifest version",
                ["Mv2MultipleReasons"] = "Manifest and other disable reasons",
                ["Mv2OtherDisabled"] = "Disabled for another reason",
                ["Mv2Unknown"] = "Unknown status",
                ["ReportHint"] = "The report includes only versions, states and counts. It excludes profile and extension names, IDs, URLs and paths.",
                ["ReportCopied"] = "Redacted report copied.",
                ["ReportFailed"] = "Could not copy the report. Try again.",
                ["LanguageLabel"] = "Language",
                ["HeroTitle"] = "Keep Manifest V2 working",
                ["HeroSubtitle"] = "Automatically check Chrome, restore installed MV2 extensions, and safely apply the patch in memory.",
                ["CheckingChrome"] = "Checking Chrome…",
                ["VersionPlaceholder"] = "Version: —",
                ["Version"] = "Version: {0}",
                ["FindingChrome"] = "Looking for chrome.exe…",
                ["BrowserStatus"] = "Browser status",
                ["LaunchOptions"] = "Launch options",
                ["OpenExtensions"] = "Open the extensions manager",
                ["LaunchButton"] = "Launch Chrome with Manifest V2",
                ["Refresh"] = "Check again",
                ["Hint"] = "Install an extension only once. The launcher closes after Chrome opens successfully.",
                ["TechnicalDetails"] = "Technical details",
                ["NoAnalysis"] = "No analysis data yet.",
                ["AnalyzingSemantic"] = "Analyzing semantic signatures…",
                ["Ready"] = "Ready — a safe patch target was found",
                ["ReadyCached"] = "Ready — verified cache ({0} ms)",
                ["ReadyAutomatic"] = "Ready — offsets found automatically ({0} ms)",
                ["NoSafeTarget"] = "No safe patch target was found",
                ["CannotOpenChrome"] = "Chrome could not be launched",
                ["UnsupportedChrome"] = "This Chrome build does not match the semantic signature. The tool stopped safely without changing anything.",
                ["CannotAnalyze"] = "Chrome could not be analyzed",
                ["AnalysisError"] = "Analysis error",
                ["LaunchSuccessTitle"] = "Chrome launched with Manifest V2",
                ["LaunchSuccess"] = "The RAM patch was verified on PID {0}.",
                ["LaunchSuccessWithRepair"] = "The RAM patch was verified on PID {0}. Automatically restored {1} MV2 extension(s).",
                ["ChromeRunning"] = "Chrome is running ({0} processes)",
                ["ChromeClosed"] = "Chrome is closed — ready to launch",
                ["CloseChrome"] = "Close every Chrome window completely. The Launch button will become available again in a few seconds.",
                ["CreateShortcut"] = "Create one-click shortcut",
                ["ShortcutCreated"] = "Shortcut created",
                ["ShortcutError"] = "Could not create shortcut",
                ["OpenChromeNormally"] = "Open Chrome normally",
                ["NormalChromeOpened"] = "Chrome opened normally",
                ["NormalChromeHint"] = "This Chrome session does not have the MV2 patch.",
                ["AutoLaunchUnavailable"] = "Could not launch Chrome with MV2",
                ["CheckUpdates"] = "Check for updates",
                ["CheckingUpdates"] = "Checking for updates…",
                ["UpToDate"] = "The app is up to date.",
                ["UpdateAvailable"] = "Version {0} is available.",
                ["ReviewUpdateBeforeLaunch"] = "A newer launcher is available. Choose Install update, or launch Chrome manually.",
                ["InstallUpdate"] = "Install update",
                ["InstallingUpdate"] = "Downloading and installing version {0}…",
                ["UpdateCheckFailed"] = "Could not check for updates: {0}",
                ["UpdateInstallFailed"] = "Could not install update: {0}",
                ["SettingsSaveFailed"] = "Could not save settings",
                ["RestartUnpatched"] = "Close and restart unpatched Chrome (unsaved work may be lost)",
                ["CloseSessionDialogTitle"] = "Close running Chrome session?",
                ["CloseSessionDialogContent"] = "All windows belonging to this Chrome session will be closed. Any unsaved work may be lost. Do you want to continue?",
                ["CloseSessionConfirm"] = "Close and restart",
                ["Cancel"] = "Cancel",
                ["ForceCloseDialogTitle"] = "Force close Chrome?",
                ["ForceCloseDialogContent"] = "Chrome is still running and could not be closed gracefully. Force closing will discard any unsaved work immediately. Do you want to force close all matching windows?",
                ["ForceCloseConfirm"] = "Force close",
                ["CannotRestartRunningChrome"] = "Chrome is running and cannot be restarted safely. Another session, different profile, or unrelated process was detected. Please close Chrome manually.",
                ["CloseChromeFailed"] = "Could not close the running Chrome session. Please close all Chrome windows manually."
            },
            [Russian] = new Dictionary<string, string>
            {
                ["SessionNoChrome"] = "На момент проверки Chrome не был запущен.",
                ["SessionPatched"] = "На момент проверки патч MV2 в текущем сеансе Chrome был подтверждён.",
                ["SessionUnpatched"] = "На момент проверки Chrome работал без патча MV2.",
                ["SessionPartial"] = "Патч применён частично. Закройте Chrome и повторите попытку.",
                ["SessionUnknown"] = "Не удалось проверить сеанс Chrome. Проверьте папку данных и повторите сканирование.",
                ["Unclassified"] = "Записи без версии манифеста: {0}. Они не включены в общее число записей MV2.",
                ["ProfilesHeader"] = "Профили Chrome и MV2",
                ["ProfileAutomatic"] = "На выбор Chrome",
                ["ScanProfiles"] = "Проверить снова",
                ["CopyReport"] = "Копировать отчёт",
                ["ProfileAutoHint"] = "При запуске Chrome сам выберет профиль. При восстановлении проверяются все профили. Сохранённые настройки не подтверждают, что расширение работает.",
                ["ProfileSelectedHint"] = "Запуск, создание ярлыка и восстановление относятся только к выбранному профилю. Сохранённые настройки не подтверждают, что расширение работает.",
                ["ProfileReading"] = "Чтение профилей…",
                ["ProfileIncomplete"] = "Часть данных недоступна. Проверьте папку профиля и повторите сканирование.",
                ["ProfileUnavailable"] = "Неполные данные",
                ["ProfileCount"] = "Профилей: {0} · Записей MV2: {1}",
                ["Mv2Count"] = "Записей MV2: {0}",
                ["Mv2NoRecordedBlock"] = "Причина отключения не указана",
                ["Mv2ManifestOnly"] = "Отключено из-за версии манифеста",
                ["Mv2MultipleReasons"] = "Отключено из-за версии манифеста и по другим причинам",
                ["Mv2OtherDisabled"] = "Отключено по другой причине",
                ["Mv2Unknown"] = "Состояние неизвестно",
                ["ReportHint"] = "В отчёте указаны только версии, состояния и количество записей. Имена профилей, названия расширений, идентификаторы, URL и пути не включены.",
                ["ReportCopied"] = "Обезличенный отчёт скопирован.",
                ["ReportFailed"] = "Не удалось скопировать отчёт. Повторите попытку.",
                ["LanguageLabel"] = "Язык",
                ["HeroTitle"] = "Поддержка Manifest V2",
                ["HeroSubtitle"] = "Лаунчер проверяет Chrome, восстанавливает установленные расширения MV2 и применяет патч в оперативной памяти.",
                ["CheckingChrome"] = "Проверка Chrome…",
                ["VersionPlaceholder"] = "Версия: —",
                ["Version"] = "Версия: {0}",
                ["FindingChrome"] = "Поиск chrome.exe…",
                ["BrowserStatus"] = "Состояние браузера",
                ["LaunchOptions"] = "Параметры запуска",
                ["OpenExtensions"] = "Открыть страницу расширений",
                ["LaunchButton"] = "Запустить Chrome с Manifest V2",
                ["Refresh"] = "Проверить снова",
                ["Hint"] = "Расширение нужно установить только один раз. После успешного запуска Chrome лаунчер закроется автоматически.",
                ["TechnicalDetails"] = "Технические сведения",
                ["NoAnalysis"] = "Результатов анализа пока нет.",
                ["AnalyzingSemantic"] = "Анализ семантических сигнатур…",
                ["Ready"] = "Готово — найдена безопасная точка для патча",
                ["ReadyCached"] = "Готово — кэш проверен ({0} мс)",
                ["ReadyAutomatic"] = "Готово — смещения найдены автоматически ({0} мс)",
                ["NoSafeTarget"] = "Не найдена безопасная точка для патча",
                ["CannotOpenChrome"] = "Не удалось запустить Chrome",
                ["UnsupportedChrome"] = "Эта сборка Chrome не соответствует семантической сигнатуре. Лаунчер остановился, не внося изменений.",
                ["CannotAnalyze"] = "Не удалось проанализировать Chrome",
                ["AnalysisError"] = "Ошибка анализа",
                ["LaunchSuccessTitle"] = "Chrome запущен с Manifest V2",
                ["LaunchSuccess"] = "Патч в памяти процесса с PID {0} проверен.",
                ["LaunchSuccessWithRepair"] = "Патч в памяти процесса с PID {0} проверен. Восстановлено расширений MV2: {1}.",
                ["ChromeRunning"] = "Chrome запущен. Процессов: {0}",
                ["ChromeClosed"] = "Chrome закрыт и готов к запуску",
                ["CloseChrome"] = "Закройте все окна Chrome. Через несколько секунд кнопка запуска снова станет доступна.",
                ["CreateShortcut"] = "Создать ярлык",
                ["ShortcutCreated"] = "Ярлык создан",
                ["ShortcutError"] = "Не удалось создать ярлык",
                ["OpenChromeNormally"] = "Открыть Chrome без патча",
                ["NormalChromeOpened"] = "Chrome запущен в обычном режиме",
                ["NormalChromeHint"] = "В этом сеансе Chrome патч MV2 не применялся.",
                ["AutoLaunchUnavailable"] = "Не удалось автоматически запустить Chrome с MV2",
                ["CheckUpdates"] = "Проверить обновления",
                ["CheckingUpdates"] = "Проверка обновлений…",
                ["UpToDate"] = "Установлена последняя версия.",
                ["UpdateAvailable"] = "Доступна версия {0}.",
                ["ReviewUpdateBeforeLaunch"] = "Доступна новая версия лаунчера. Нажмите «Установить обновление» или запустите Chrome вручную.",
                ["InstallUpdate"] = "Установить обновление",
                ["InstallingUpdate"] = "Загрузка и установка версии {0}…",
                ["UpdateCheckFailed"] = "Не удалось проверить обновления: {0}",
                ["UpdateInstallFailed"] = "Не удалось установить обновление: {0}",
                ["SettingsSaveFailed"] = "Не удалось сохранить настройки",
                ["RestartUnpatched"] = "Перезапускать Chrome, если патч не применён (несохранённые данные могут быть потеряны)",
                ["CloseSessionDialogTitle"] = "Завершить текущий сеанс Chrome?",
                ["CloseSessionDialogContent"] = "Все окна этого сеанса Chrome будут закрыты. Несохранённые данные могут быть потеряны. Продолжить?",
                ["CloseSessionConfirm"] = "Закрыть и перезапустить",
                ["Cancel"] = "Отмена",
                ["ForceCloseDialogTitle"] = "Принудительно закрыть Chrome?",
                ["ForceCloseDialogContent"] = "Chrome не удалось закрыть обычным способом. При принудительном закрытии все несохранённые данные будут потеряны. Принудительно закрыть все окна этого сеанса?",
                ["ForceCloseConfirm"] = "Закрыть принудительно",
                ["CannotRestartRunningChrome"] = "Безопасный перезапуск невозможен: обнаружен другой сеанс, профиль или посторонний процесс. Закройте Chrome вручную.",
                ["CloseChromeFailed"] = "Не удалось завершить сеанс Chrome. Закройте все окна Chrome вручную."
            },
            [SimplifiedChinese] = new Dictionary<string, string>
            {
                ["SessionNoChrome"] = "扫描时：Chrome 未运行。",
                ["SessionPatched"] = "扫描时：已验证 Chrome 会话中的 MV2 补丁。",
                ["SessionUnpatched"] = "扫描时：Chrome 正在运行，未应用 MV2 补丁。",
                ["SessionPartial"] = "扫描时：补丁不完整。请关闭 Chrome 后重试。",
                ["SessionUnknown"] = "无法验证 Chrome 会话。请检查用户数据目录并重新扫描。",
                ["Unclassified"] = "有 {0} 项缺少清单版本，未计入 MV2 总数。",
                ["ProfilesHeader"] = "Chrome 个人资料与 MV2",
                ["ProfileAutomatic"] = "由 Chrome 选择",
                ["ScanProfiles"] = "重新扫描",
                ["CopyReport"] = "复制报告",
                ["ProfileAutoHint"] = "Chrome 自动选择个人资料。恢复时检查全部个人资料。下方为已保存的设置，不代表扩展程序正在运行。",
                ["ProfileSelectedHint"] = "启动、快捷方式和恢复仅使用所选个人资料。已保存的设置不代表扩展程序正在运行。",
                ["ProfileReading"] = "正在读取个人资料…",
                ["ProfileIncomplete"] = "部分数据不可用。请检查个人资料目录并重新扫描。",
                ["ProfileUnavailable"] = "数据不完整",
                ["ProfileCount"] = "个人资料：{0} · MV2 记录：{1}",
                ["Mv2Count"] = "MV2 记录：{0}",
                ["Mv2NoRecordedBlock"] = "未发现停用原因",
                ["Mv2ManifestOnly"] = "因清单版本停用",
                ["Mv2MultipleReasons"] = "因清单版本和其他原因停用",
                ["Mv2OtherDisabled"] = "因其他原因停用",
                ["Mv2Unknown"] = "状态未知",
                ["ReportHint"] = "报告仅包含版本、状态和数量，不含个人资料或扩展名称、ID、网址和路径。",
                ["ReportCopied"] = "已复制脱敏报告。",
                ["ReportFailed"] = "无法复制报告，请重试。",
                ["LanguageLabel"] = "语言",
                ["HeroTitle"] = "让 Manifest V2 保持可用",
                ["HeroSubtitle"] = "自动检测 Chrome、恢复已安装的 MV2 扩展，并在内存中安全应用补丁。",
                ["CheckingChrome"] = "正在检测 Chrome…",
                ["VersionPlaceholder"] = "版本：—",
                ["Version"] = "版本：{0}",
                ["FindingChrome"] = "正在查找 chrome.exe…",
                ["BrowserStatus"] = "浏览器状态",
                ["LaunchOptions"] = "启动选项",
                ["OpenExtensions"] = "打开扩展程序管理页面",
                ["LaunchButton"] = "使用 Manifest V2 启动 Chrome",
                ["Refresh"] = "重新检测",
                ["Hint"] = "扩展只需安装一次。Chrome 成功启动后，启动器会自动关闭。",
                ["TechnicalDetails"] = "技术详情",
                ["NoAnalysis"] = "暂无分析数据。",
                ["AnalyzingSemantic"] = "正在分析语义特征…",
                ["Ready"] = "已就绪 — 找到安全的补丁目标",
                ["ReadyCached"] = "已就绪 — 缓存已验证（{0} 毫秒）",
                ["ReadyAutomatic"] = "已就绪 — 已自动定位偏移（{0} 毫秒）",
                ["NoSafeTarget"] = "未找到安全的补丁目标",
                ["CannotOpenChrome"] = "无法启动 Chrome",
                ["UnsupportedChrome"] = "此 Chrome 版本与语义特征不匹配。工具已安全停止，未进行任何更改。",
                ["CannotAnalyze"] = "无法分析 Chrome",
                ["AnalysisError"] = "分析错误",
                ["LaunchSuccessTitle"] = "Chrome 已使用 Manifest V2 启动",
                ["LaunchSuccess"] = "已在 PID {0} 上验证内存补丁。",
                ["LaunchSuccessWithRepair"] = "已在 PID {0} 上验证内存补丁。已自动恢复 {1} 个 MV2 扩展。",
                ["ChromeRunning"] = "Chrome 正在运行（{0} 个进程）",
                ["ChromeClosed"] = "Chrome 已关闭 — 可以启动",
                ["CloseChrome"] = "请完全关闭所有 Chrome 窗口。启动按钮将在几秒后重新启用。",
                ["CreateShortcut"] = "创建一键启动快捷方式",
                ["ShortcutCreated"] = "快捷方式已创建",
                ["ShortcutError"] = "无法创建快捷方式",
                ["OpenChromeNormally"] = "正常打开 Chrome",
                ["NormalChromeOpened"] = "已正常打开 Chrome",
                ["NormalChromeHint"] = "此 Chrome 会话未应用 MV2 补丁。",
                ["AutoLaunchUnavailable"] = "无法使用 MV2 启动 Chrome",
                ["CheckUpdates"] = "检查更新",
                ["CheckingUpdates"] = "正在检查更新…",
                ["UpToDate"] = "应用已是最新版本。",
                ["UpdateAvailable"] = "版本 {0} 可用。",
                ["ReviewUpdateBeforeLaunch"] = "发现新版启动器。请选择安装更新，或手动启动 Chrome。",
                ["InstallUpdate"] = "安装更新",
                ["InstallingUpdate"] = "正在下载并安装版本 {0}…",
                ["UpdateCheckFailed"] = "无法检查更新：{0}",
                ["UpdateInstallFailed"] = "无法安装更新：{0}",
                ["SettingsSaveFailed"] = "无法保存设置",
                ["RestartUnpatched"] = "关闭并重启未打补丁的 Chrome（未保存的内容可能会丢失）",
                ["CloseSessionDialogTitle"] = "关闭正在运行的 Chrome 会话？",
                ["CloseSessionDialogContent"] = "属于此 Chrome 会话的所有窗口都将被关闭。任何未保存的内容都可能会丢失。是否继续？",
                ["CloseSessionConfirm"] = "关闭并重启",
                ["Cancel"] = "取消",
                ["ForceCloseDialogTitle"] = "强制关闭 Chrome？",
                ["ForceCloseDialogContent"] = "Chrome 仍在运行且无法正常关闭。强制关闭将立即丢弃所有未保存的内容。是否强制关闭所有匹配的窗口？",
                ["ForceCloseConfirm"] = "强制关闭",
                ["CannotRestartRunningChrome"] = "Chrome 正在运行且无法安全重启。检测到其他会话、不同配置文件或不相关的进程。请手动关闭 Chrome。",
                ["CloseChromeFailed"] = "无法关闭正在运行的 Chrome 会话。请手动关闭所有 Chrome 窗口。"
            }
        };

    public static string CurrentLanguage { get; private set; } = English;

    public static void Initialize()
    {
        var saved = TryReadSavedLanguage();
        CurrentLanguage = NormalizeLanguage(saved ?? CultureInfo.CurrentUICulture.Name);
    }

    public static void SetLanguage(string language)
    {
        CurrentLanguage = NormalizeLanguage(language);
        try
        {
            var directory = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(directory);
            File.WriteAllText(SettingsPath, CurrentLanguage);
        }
        catch (IOException)
        {
            // Language selection still applies for the current session.
        }
        catch (UnauthorizedAccessException)
        {
            // Language selection still applies for the current session.
        }
    }

    public static string Text(string key, params object[] arguments)
    {
        var language = Translations.TryGetValue(CurrentLanguage, out var selected)
            ? selected
            : Translations[English];
        var value = language.TryGetValue(key, out var translated)
            ? translated
            : Translations[English].GetValueOrDefault(key, key);
        return arguments.Length == 0
            ? value
            : string.Format(CultureInfo.CurrentCulture, value, arguments);
    }

    private static string? TryReadSavedLanguage()
    {
        try
        {
            return File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string NormalizeLanguage(string language)
    {
        if (language.Equals(Russian, StringComparison.OrdinalIgnoreCase) ||
            language.StartsWith("ru-", StringComparison.OrdinalIgnoreCase))
        {
            return Russian;
        }

        if (language.StartsWith("vi", StringComparison.OrdinalIgnoreCase))
        {
            return Vietnamese;
        }

        if (language.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            return SimplifiedChinese;
        }

        return English;
    }
}
