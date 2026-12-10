using System.Globalization;

namespace Mv2Enabler_Gui;

internal static class LocalizationService
{
    private const string Vietnamese = "vi";
    private const string English = "en";
    private const string SimplifiedChinese = "zh-CN";
    private const string Russian = "ru";
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ChromeMv2Launcher",
        "language.txt");

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Translations =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            [Vietnamese] = new Dictionary<string, string>
            {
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
                ["CloseChromeFailed"] = "Could not close the running Chrome session. Please close all Chrome windows manually.",
                ["DetectedBrowsers"] = "Detected browser installations",
                ["NoBrowsersFound"] = "No supported browsers found",
                ["NoBrowsersFoundHint"] = "Install a supported Chromium browser or check its installation path.",
                ["BrowserDiscoveryComplete"] = "Browser discovery completed",
                ["CompatibleBrowserCount"] = "Compatible: {0} of {1}",
                ["BrowserLocationsInCards"] = "Installation paths and analysis results are displayed below.",
                ["BrowserLaunchWithMv2"] = "Launch with MV2",
                ["BrowserCreateShortcut"] = "Create desktop shortcut",
                ["BrowserOpenNormally"] = "Open normally",
                ["BrowserAnalysisError"] = "Analysis failed",
                ["BrowserUnsupported"] = "No verified safe patch was found for this installation.",
                ["BrowserProcessClosed"] = "Browser is not running",
                ["BrowserProcessRunning"] = "Browser is running ({0} processes)",
                ["BrowserProcessUnknown"] = "Some browser processes could not be identified.",
                ["NoBrowserProcessesRunning"] = "No supported browser processes are running",
                ["TotalRunningProcesses"] = "Running browser processes: {0}",
                ["MultiBrowserHint"] = "Each browser has its own MV2 launcher shortcut. The original browser files are not modified.",
            },
            [SimplifiedChinese] = new Dictionary<string, string>
            {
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
            },
            [Russian] = new Dictionary<string, string>
            {
                ["LanguageLabel"] = "Язык",
                ["HeroTitle"] = "Сохраните работу Manifest V2",
                ["HeroSubtitle"] = "Автоматическая проверка браузера, восстановление установленных расширений MV2 и безопасный патч в оперативной памяти.",
                ["CheckingChrome"] = "Проверка Chrome…",
                ["VersionPlaceholder"] = "Версия: —",
                ["Version"] = "Версия: {0}",
                ["FindingChrome"] = "Поиск chrome.exe…",
                ["BrowserStatus"] = "Статус браузера",
                ["LaunchOptions"] = "Параметры запуска",
                ["OpenExtensions"] = "Открыть страницу управления расширениями",
                ["LaunchButton"] = "Запустить Chrome с Manifest V2",
                ["Refresh"] = "Проверить снова",
                ["Hint"] = "Расширение достаточно установить один раз. Лаунчер автоматически закроется после успешного запуска Chrome.",
                ["TechnicalDetails"] = "Технические подробности",
                ["NoAnalysis"] = "Данных анализа пока нет.",
                ["AnalyzingSemantic"] = "Анализ семантических сигнатур…",
                ["Ready"] = "Готово — найдена безопасная цель для патча",
                ["ReadyCached"] = "Готово — проверенный кэш ({0} мс)",
                ["ReadyAutomatic"] = "Готово — смещения найдены автоматически ({0} мс)",
                ["NoSafeTarget"] = "Безопасная цель для патча не найдена",
                ["CannotOpenChrome"] = "Не удалось запустить браузер",
                ["UnsupportedChrome"] = "Эта сборка браузера не соответствует семантической сигнатуре. Инструмент безопасно остановился, ничего не меняя.",
                ["CannotAnalyze"] = "Не удалось проанализировать браузер",
                ["AnalysisError"] = "Ошибка анализа",
                ["LaunchSuccessTitle"] = "Chrome запущен с Manifest V2",
                ["LaunchSuccess"] = "RAM-патч подтверждён для PID {0}.",
                ["LaunchSuccessWithRepair"] = "RAM-патч подтверждён для PID {0}. Автоматически восстановлено расширений MV2: {1}.",
                ["ChromeRunning"] = "Chrome запущен (процессов: {0})",
                ["ChromeClosed"] = "Chrome закрыт — можно запускать",
                ["CloseChrome"] = "Полностью закройте все окна браузера. Кнопка запуска снова станет активной через несколько секунд.",
                ["CreateShortcut"] = "Создать ярлык в один клик",
                ["ShortcutCreated"] = "Ярлык создан",
                ["ShortcutError"] = "Не удалось создать ярлык",
                ["OpenChromeNormally"] = "Открыть Chrome как обычно",
                ["NormalChromeOpened"] = "Chrome открыт в обычном режиме",
                ["NormalChromeHint"] = "В этой сессии Chrome патч MV2 не применён.",
                ["AutoLaunchUnavailable"] = "Не удалось запустить браузер с MV2",
                ["CheckUpdates"] = "Проверить обновления",
                ["CheckingUpdates"] = "Проверка обновлений…",
                ["UpToDate"] = "Установлена актуальная версия.",
                ["UpdateAvailable"] = "Доступна версия {0}.",
                ["ReviewUpdateBeforeLaunch"] = "Доступна новая версия лаунчера. Нажмите «Установить обновление» или запустите браузер вручную.",
                ["InstallUpdate"] = "Установить обновление",
                ["InstallingUpdate"] = "Загрузка и установка версии {0}…",
                ["UpdateCheckFailed"] = "Не удалось проверить обновления: {0}",
                ["UpdateInstallFailed"] = "Не удалось установить обновление: {0}",
                ["SettingsSaveFailed"] = "Не удалось сохранить настройки",
                ["RestartUnpatched"] = "Закрыть и перезапустить непропатченный браузер (несохранённые данные могут быть потеряны)",
                ["CloseSessionDialogTitle"] = "Закрыть запущенную сессию браузера?",
                ["CloseSessionDialogContent"] = "Все окна этой сессии браузера будут закрыты. Несохранённые данные могут быть потеряны. Продолжить?",
                ["CloseSessionConfirm"] = "Закрыть и перезапустить",
                ["Cancel"] = "Отмена",
                ["ForceCloseDialogTitle"] = "Принудительно закрыть браузер?",
                ["ForceCloseDialogContent"] = "Браузер всё ещё запущен и не закрылся штатно. Принудительное закрытие немедленно удалит все несохранённые данные. Принудительно закрыть все соответствующие окна?",
                ["ForceCloseConfirm"] = "Закрыть принудительно",
                ["CannotRestartRunningChrome"] = "Браузер запущен и не может быть безопасно перезапущен. Обнаружена другая сессия, другой профиль или посторонний процесс. Закройте браузер вручную.",
                ["CloseChromeFailed"] = "Не удалось закрыть запущенную сессию браузера. Закройте все окна браузера вручную.",
                ["DetectedBrowsers"] = "Обнаруженные браузеры",
                ["NoBrowsersFound"] = "Поддерживаемые браузеры не найдены",
                ["NoBrowsersFoundHint"] = "Установите поддерживаемый браузер на базе Chromium или проверьте путь к его установке.",
                ["BrowserDiscoveryComplete"] = "Поиск браузеров завершён",
                ["CompatibleBrowserCount"] = "Совместимо: {0} из {1}",
                ["BrowserLocationsInCards"] = "Пути установки и результаты анализа показаны ниже.",
                ["BrowserLaunchWithMv2"] = "Запустить с MV2",
                ["BrowserCreateShortcut"] = "Создать ярлык на рабочем столе",
                ["BrowserOpenNormally"] = "Открыть как обычно",
                ["BrowserAnalysisError"] = "Ошибка анализа",
                ["BrowserUnsupported"] = "Для этой установки не найден проверенный безопасный патч.",
                ["BrowserProcessClosed"] = "Браузер не запущен",
                ["BrowserProcessRunning"] = "Браузер запущен (процессов: {0})",
                ["BrowserProcessUnknown"] = "Некоторые процессы браузера не удалось идентифицировать.",
                ["NoBrowserProcessesRunning"] = "Процессы поддерживаемых браузеров не запущены",
                ["TotalRunningProcesses"] = "Запущено процессов браузеров: {0}",
                ["MultiBrowserHint"] = "У каждого браузера свой ярлык запуска с MV2. Оригинальные файлы браузера не изменяются."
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

    private static string NormalizeLanguage(string language)
    {
        if (language.StartsWith("vi", StringComparison.OrdinalIgnoreCase))
        {
            return Vietnamese;
        }

        if (language.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            return SimplifiedChinese;
        }

        if (language.StartsWith("ru", StringComparison.OrdinalIgnoreCase))
        {
            return Russian;
        }

        return English;
    }
}
