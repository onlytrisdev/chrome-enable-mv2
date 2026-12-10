using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Mv2Enabler;

internal static class WindowsExtensionsPageAutomator
{
    private const int TreeScopeDescendants = 4;
    private const int UIAButtonControlTypeId = 50000;
    private const int UIACheckBoxControlTypeId = 50002;
    private const int UIATextControlTypeId = 50020;
    private const int UIAInvokePatternId = 10000;
    private const int UIATogglePatternId = 10005;
    private const int ToggleStateOn = 1;

    private static readonly Guid ClsidCUIAutomation8 = new("E22AD333-B25F-460C-83D0-0581107395C9");
    private static readonly Guid ClsidCUIAutomation = new("FF48DBA4-60EF-4201-AA87-54103EEF594E");

    public static void TriggerLoadUnpacked(Process browser, TimeSpan timeout)
    {
        var automation = CreateAutomation();
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var devModeToggled = false;

            while (stopwatch.Elapsed < timeout)
            {
                if (browser.HasExited)
                {
                    throw new InvalidOperationException(
                        $"Browser exited early with code {browser.ExitCode} while automating extensions UI.");
                }

                var window = FindBrowserWindow(browser);
                if (window == IntPtr.Zero)
                {
                    Thread.Sleep(150);
                    continue;
                }

                _ = NativeMethods.SetForegroundWindow(window);

                IUIAutomationElement? root = null;
                IUIAutomationCondition? trueCondition = null;
                IUIAutomationElementArray? elements = null;
                try
                {
                    automation.ElementFromHandle(window, out root);
                    if (root is null)
                    {
                        Thread.Sleep(150);
                        continue;
                    }

                    automation.CreateTrueCondition(out trueCondition);
                    root.FindAll(TreeScopeDescendants, trueCondition, out elements);
                    if (elements is null)
                    {
                        Thread.Sleep(150);
                        continue;
                    }

                    elements.get_Length(out var count);
                    IUIAutomationElement? devModeElement = null;
                    IUIAutomationElement? loadUnpackedElement = null;

                    for (var index = 0; index < count; index++)
                    {
                        elements.GetElement(index, out var element);
                        if (element is null)
                        {
                            continue;
                        }

                        var keepElement = false;
                        try
                        {
                            element.get_CurrentAutomationId(out var automationId);
                            element.get_CurrentName(out var name);
                            element.get_CurrentControlType(out var controlType);

                            if (loadUnpackedElement is null &&
                                IsLoadUnpackedControl(automationId, name, controlType))
                            {
                                loadUnpackedElement = element;
                                keepElement = true;
                            }
                            else if (devModeElement is null &&
                                     IsDeveloperModeControl(automationId, name, controlType))
                            {
                                devModeElement = element;
                                keepElement = true;
                            }
                        }
                        catch (COMException)
                        {
                            // Transient element disappeared during WebUI render; ignore.
                        }
                        finally
                        {
                            if (!keepElement)
                            {
                                Marshal.ReleaseComObject(element);
                            }
                        }
                    }

                    try
                    {
                        if (loadUnpackedElement is not null && IsElementEnabled(loadUnpackedElement))
                        {
                            ActivateElement(loadUnpackedElement);
                            return;
                        }

                        if (!devModeToggled && devModeElement is not null && IsElementEnabled(devModeElement))
                        {
                            if (EnsureDeveloperModeOn(devModeElement))
                            {
                                devModeToggled = true;
                                Thread.Sleep(400);
                                continue;
                            }
                        }
                    }
                    finally
                    {
                        if (loadUnpackedElement is not null)
                        {
                            Marshal.ReleaseComObject(loadUnpackedElement);
                        }

                        if (devModeElement is not null)
                        {
                            Marshal.ReleaseComObject(devModeElement);
                        }
                    }
                }
                catch (COMException)
                {
                    // UIA tree may rebuild while navigation settles; retry until timeout.
                }
                finally
                {
                    if (elements is not null)
                    {
                        Marshal.ReleaseComObject(elements);
                    }

                    if (trueCondition is not null)
                    {
                        Marshal.ReleaseComObject(trueCondition);
                    }

                    if (root is not null)
                    {
                        Marshal.ReleaseComObject(root);
                    }
                }

                Thread.Sleep(200);
            }

            throw new TimeoutException(
                "Timed out waiting for the Developer mode / Load unpacked controls via Windows UI Automation.");
        }
        finally
        {
            Marshal.ReleaseComObject(automation);
        }
    }

    public static string ReadPageText(Process browser)
    {
        try
        {
            var window = FindBrowserWindow(browser);
            if (window == IntPtr.Zero)
            {
                return string.Empty;
            }

            var automation = CreateAutomation();
            IUIAutomationElement? root = null;
            IUIAutomationCondition? trueCondition = null;
            IUIAutomationElementArray? elements = null;
            try
            {
                automation.ElementFromHandle(window, out root);
                if (root is null)
                {
                    return string.Empty;
                }

                automation.CreateTrueCondition(out trueCondition);
                root.FindAll(TreeScopeDescendants, trueCondition, out elements);
                if (elements is null)
                {
                    return string.Empty;
                }

                elements.get_Length(out var count);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var items = new List<string>();

                for (var index = 0; index < count && items.Count < 120; index++)
                {
                    elements.GetElement(index, out var element);
                    if (element is null)
                    {
                        continue;
                    }

                    try
                    {
                        element.get_CurrentControlType(out var controlType);
                        if (controlType is not (UIATextControlTypeId or UIAButtonControlTypeId or UIACheckBoxControlTypeId))
                        {
                            continue;
                        }

                        element.get_CurrentName(out var name);
                        var trimmed = name?.Trim();
                        if (!string.IsNullOrWhiteSpace(trimmed) && seen.Add(trimmed))
                        {
                            items.Add(trimmed);
                        }
                    }
                    catch (COMException)
                    {
                        // Ignore transient nodes.
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(element);
                    }
                }

                return string.Join(" | ", items);
            }
            finally
            {
                if (elements is not null)
                {
                    Marshal.ReleaseComObject(elements);
                }

                if (trueCondition is not null)
                {
                    Marshal.ReleaseComObject(trueCondition);
                }

                if (root is not null)
                {
                    Marshal.ReleaseComObject(root);
                }

                Marshal.ReleaseComObject(automation);
            }
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    private static IUIAutomation CreateAutomation()
    {
        var type = Type.GetTypeFromCLSID(ClsidCUIAutomation8) ?? Type.GetTypeFromCLSID(ClsidCUIAutomation)
            ?? throw new InvalidOperationException("Windows UI Automation COM class is unavailable.");
        return (IUIAutomation)(Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("Failed to instantiate Windows UI Automation."));
    }

    private static IntPtr FindBrowserWindow(Process browser)
    {
        using var owned = ChromeProcessScope.CaptureOwnedTree(browser);
        var ownedPids = owned.Processes.Select(p => checked((uint)p.Id)).ToHashSet();
        if (ownedPids.Count == 0)
        {
            return IntPtr.Zero;
        }

        var found = IntPtr.Zero;
        NativeMethods.EnumWindows((window, lParam) =>
        {
            NativeMethods.GetWindowThreadProcessId(window, out var pid);
            if (!ownedPids.Contains(pid) || !NativeMethods.IsWindowVisible(window))
            {
                return true;
            }

            var className = new StringBuilder(64);
            if (NativeMethods.GetClassNameW(window, className, className.Capacity) > 0 &&
                string.Equals(className.ToString(), "Chrome_WidgetWin_1", StringComparison.Ordinal))
            {
                found = window;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    private static bool IsDeveloperModeControl(string? automationId, string? name, int controlType)
    {
        if (string.Equals(automationId, "devMode", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (controlType is not (UIACheckBoxControlTypeId or UIAButtonControlTypeId))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(name) &&
               UiAutomationLabels.DeveloperModeNames.Any(label => name.Contains(label, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsLoadUnpackedControl(string? automationId, string? name, int controlType)
    {
        if (string.Equals(automationId, "loadUnpacked", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (controlType != UIAButtonControlTypeId)
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(name) &&
               UiAutomationLabels.LoadUnpackedNames.Any(label => name.Contains(label, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsElementEnabled(IUIAutomationElement element)
    {
        try
        {
            element.get_CurrentIsEnabled(out var enabled);
            return enabled != 0;
        }
        catch (COMException)
        {
            return false;
        }
    }

    private static bool EnsureDeveloperModeOn(IUIAutomationElement element)
    {
        try
        {
            element.GetCurrentPattern(UIATogglePatternId, out var patternObj);
            if (patternObj is IUIAutomationTogglePattern toggle)
            {
                try
                {
                    toggle.get_CurrentToggleState(out var state);
                    if (state != ToggleStateOn)
                    {
                        toggle.Toggle();
                    }

                    return true;
                }
                finally
                {
                    Marshal.ReleaseComObject(toggle);
                }
            }
        }
        catch (COMException)
        {
            // Fall through to InvokePattern / click fallback.
        }

        ActivateElement(element);
        return true;
    }

    private static void ActivateElement(IUIAutomationElement element)
    {
        try
        {
            element.GetCurrentPattern(UIAInvokePatternId, out var patternObj);
            if (patternObj is IUIAutomationInvokePattern invoke)
            {
                try
                {
                    invoke.Invoke();
                    return;
                }
                finally
                {
                    Marshal.ReleaseComObject(invoke);
                }
            }
        }
        catch (COMException)
        {
            // Fall back to SetFocus + Space/Enter or bounding-rect click.
        }

        try
        {
            element.SetFocus();
        }
        catch (COMException)
        {
            // Ignore focus failure.
        }

        element.get_CurrentBoundingRectangle(out var rect);
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("Target UI Automation element has empty bounding rectangle.");
        }

        var x = (int)(rect.Left + width / 2.0);
        var y = (int)(rect.Top + height / 2.0);
        ClickScreenPoint(x, y);
    }

    private static void ClickScreenPoint(int x, int y)
    {
        var screenWidth = Math.Max(1, GetSystemMetrics(0));
        var screenHeight = Math.Max(1, GetSystemMetrics(1));
        var normalizedX = (int)Math.Round(x * 65535.0 / (screenWidth - 1));
        var normalizedY = (int)Math.Round(y * 65535.0 / (screenHeight - 1));

        var inputs = new NativeMethods.Input[3];
        inputs[0].type = 0; // INPUT_MOUSE
        inputs[0].union.mouse = new NativeMethods.MouseInput
        {
            dx = normalizedX,
            dy = normalizedY,
            dwFlags = 0x0001 | 0x8000 // MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE
        };
        inputs[1].type = 0;
        inputs[1].union.mouse = new NativeMethods.MouseInput
        {
            dwFlags = 0x0002 // MOUSEEVENTF_LEFTDOWN
        };
        inputs[2].type = 0;
        inputs[2].union.mouse = new NativeMethods.MouseInput
        {
            dwFlags = 0x0004 // MOUSEEVENTF_LEFTUP
        };

        _ = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>());
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [StructLayout(LayoutKind.Sequential)]
    private struct TagRect
    {
        public double Left;
        public double Top;
        public double Right;
        public double Bottom;
    }

    [ComImport]
    [Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void CompareElements(IUIAutomationElement el1, IUIAutomationElement el2, out int areSame);
        void CompareRuntimeIds(IntPtr runtimeId1, IntPtr runtimeId2, out int areSame);
        void GetRootElement(out IUIAutomationElement root);
        void ElementFromHandle(IntPtr hwnd, out IUIAutomationElement element);
        void ElementFromPoint(long pt, out IUIAutomationElement element);
        void GetFocusedElement(out IUIAutomationElement element);
        void GetRootElementBuildCache(IntPtr cacheRequest, out IUIAutomationElement root);
        void ElementFromHandleBuildCache(IntPtr hwnd, IntPtr cacheRequest, out IUIAutomationElement element);
        void ElementFromPointBuildCache(long pt, IntPtr cacheRequest, out IUIAutomationElement element);
        void GetFocusedElementBuildCache(IntPtr cacheRequest, out IUIAutomationElement element);
        void CreateTreeWalker(IUIAutomationCondition pCondition, out IntPtr walker);
        void get_ControlViewWalker(out IntPtr walker);
        void get_ContentViewWalker(out IntPtr walker);
        void get_RawViewWalker(out IntPtr walker);
        void get_RawViewCondition(out IUIAutomationCondition condition);
        void get_ControlViewCondition(out IUIAutomationCondition condition);
        void get_ContentViewCondition(out IUIAutomationCondition condition);
        void CreateCacheRequest(out IntPtr cacheRequest);
        void CreateTrueCondition(out IUIAutomationCondition newCondition);
    }

    [ComImport]
    [Guid("352FFBA8-0973-437C-A61F-F64CAFD81DF9")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationCondition
    {
    }

    [ComImport]
    [Guid("14314595-B4BC-4055-95F2-58F2E42C9855")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElementArray
    {
        void get_Length(out int length);
        void GetElement(int index, out IUIAutomationElement element);
    }

    [ComImport]
    [Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId(out IntPtr runtimeId);
        void FindFirst(int scope, IUIAutomationCondition condition, out IUIAutomationElement found);
        void FindAll(int scope, IUIAutomationCondition condition, out IUIAutomationElementArray found);
        void FindFirstBuildCache(int scope, IUIAutomationCondition condition, IntPtr cacheRequest, out IUIAutomationElement found);
        void FindAllBuildCache(int scope, IUIAutomationCondition condition, IntPtr cacheRequest, out IUIAutomationElementArray found);
        void BuildUpdatedCache(IntPtr cacheRequest, out IUIAutomationElement updatedElement);
        void GetCurrentPropertyValue(int propertyId, out object retVal);
        void GetCurrentPropertyValueEx(int propertyId, int ignoreDefaultValue, out object retVal);
        void GetCachedPropertyValue(int propertyId, out object retVal);
        void GetCachedPropertyValueEx(int propertyId, int ignoreDefaultValue, out object retVal);
        void GetCurrentPatternAs(int patternId, ref Guid riid, out IntPtr patternObject);
        void GetCachedPatternAs(int patternId, ref Guid riid, out IntPtr patternObject);
        void GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object patternObject);
        void GetCachedPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object patternObject);
        void GetCachedParent(out IUIAutomationElement parent);
        void GetCachedChildren(out IUIAutomationElementArray children);
        void get_CurrentProcessId(out int retVal);
        void get_CurrentControlType(out int retVal);
        void get_CurrentLocalizedControlType([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentName([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentAcceleratorKey([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentAccessKey([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentHasKeyboardFocus(out int retVal);
        void get_CurrentIsKeyboardFocusable(out int retVal);
        void get_CurrentIsEnabled(out int retVal);
        void get_CurrentAutomationId([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentClassName([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentHelpText([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentCulture(out int retVal);
        void get_CurrentIsControlElement(out int retVal);
        void get_CurrentIsContentElement(out int retVal);
        void get_CurrentIsPassword(out int retVal);
        void get_CurrentNativeWindowHandle(out IntPtr retVal);
        void get_CurrentItemType([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentIsOffscreen(out int retVal);
        void get_CurrentOrientation(out int retVal);
        void get_CurrentFrameworkId([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentIsRequiredForForm(out int retVal);
        void get_CurrentItemStatus([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void get_CurrentBoundingRectangle(out TagRect retVal);
    }

    [ComImport]
    [Guid("FB377FBE-8EA6-46D5-9C73-6499642D3059")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationInvokePattern
    {
        void Invoke();
    }

    [ComImport]
    [Guid("94CF8058-9B8D-4AB9-8BFD-4CD0A33C8C70")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationTogglePattern
    {
        void Toggle();
        void get_CurrentToggleState(out int retVal);
    }
}