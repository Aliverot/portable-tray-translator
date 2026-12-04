using System.Runtime.InteropServices;
using System.Text;

namespace TraductorRapido.Interop;

/// <summary>
/// Captura texto seleccionado mediante Windows UI Automation (COM nativo, TextPattern)
/// ejecutado en un hilo MTA del ThreadPool con tiempo límite corto para no bloquear la UI.
/// </summary>
internal static class UiAutomationCapture
{
    private const int UIA_TextPatternId = 10014;
    private const int MaxSelectionLength = 65536;
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMilliseconds(180);

    private static readonly Guid ClsidCUIAutomation8 = new("E22AD333-B25F-460C-83D0-0581107395C9");
    private static readonly Guid ClsidCUIAutomation = new("FF48DBA4-60EF-4201-AA87-54103EEF594E");

    public static async Task<string?> TryCaptureSelectedTextAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            // Regla crítica: ejecutar UI Automation en un hilo MTA del ThreadPool, nunca en el hilo STA de la UI.
            Task<string?> workTask = Task.Run(CaptureFocusedSelectionOnMtaThread);
            string? captured = await workTask.WaitAsync(CaptureTimeout, ct).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(captured) ? null : captured.Trim();
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static string? CaptureFocusedSelectionOnMtaThread()
    {
        IUIAutomation? automation = null;
        IUIAutomationElement? focusedElement = null;
        object? patternObj = null;
        IUIAutomationTextRangeArray? rangeArray = null;

        try
        {
            automation = CreateAutomationInstance();
            if (automation is null)
            {
                return null;
            }

            int hr = automation.GetFocusedElement(out focusedElement);
            if (hr < 0 || focusedElement is null)
            {
                return null;
            }

            hr = focusedElement.GetCurrentPattern(UIA_TextPatternId, out patternObj);
            if (hr < 0 || patternObj is not IUIAutomationTextPattern textPattern)
            {
                return null;
            }

            hr = textPattern.GetSelection(out rangeArray);
            if (hr < 0 || rangeArray is null)
            {
                return null;
            }

            hr = rangeArray.get_Length(out int count);
            if (hr < 0 || count <= 0)
            {
                return null;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                IUIAutomationTextRange? range = null;
                try
                {
                    if (rangeArray.GetElement(i, out range) < 0 || range is null)
                    {
                        continue;
                    }

                    if (range.GetText(MaxSelectionLength, out string? chunk) >= 0 && !string.IsNullOrEmpty(chunk))
                    {
                        if (sb.Length > 0)
                        {
                            sb.AppendLine();
                        }
                        sb.Append(chunk);
                    }
                }
                finally
                {
                    ReleaseComQuietly(range);
                }
            }

            string result = sb.ToString();
            return string.IsNullOrWhiteSpace(result) ? null : result;
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseComQuietly(rangeArray);
            ReleaseComQuietly(patternObj);
            ReleaseComQuietly(focusedElement);
            ReleaseComQuietly(automation);
        }
    }

    private static IUIAutomation? CreateAutomationInstance()
    {
        IUIAutomation? instance = TryCreateByClsid(ClsidCUIAutomation8);
        return instance ?? TryCreateByClsid(ClsidCUIAutomation);
    }

    private static IUIAutomation? TryCreateByClsid(Guid clsid)
    {
        try
        {
            Type? comType = Type.GetTypeFromCLSID(clsid, throwOnError: false);
            if (comType is null)
            {
                return null;
            }

            object? obj = Activator.CreateInstance(comType);
            if (obj is IUIAutomation automation)
            {
                return automation;
            }

            ReleaseComQuietly(obj);
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static void ReleaseComQuietly(object? comObj)
    {
        if (comObj is null)
        {
            return;
        }

        try
        {
            if (Marshal.IsComObject(comObj))
            {
                Marshal.ReleaseComObject(comObj);
            }
        }
        catch
        {
            // Ignora errores de liberación COM.
        }
    }

    [ComImport]
    [Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        [PreserveSig] int CompareElements(nint el1, nint el2, out int areSame);
        [PreserveSig] int CompareRuntimeIds(nint runtimeId1, nint runtimeId2, out int areSame);
        [PreserveSig] int GetRootElement(out nint root);
        [PreserveSig] int ElementFromHandle(nint hwnd, out nint element);
        [PreserveSig] int ElementFromPoint(long pt, out nint element);
        [PreserveSig] int GetFocusedElement([MarshalAs(UnmanagedType.Interface)] out IUIAutomationElement? element);
    }

    [ComImport]
    [Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        [PreserveSig] int SetFocus();
        [PreserveSig] int GetRuntimeId(out nint runtimeId);
        [PreserveSig] int FindFirst(int scope, nint condition, out nint found);
        [PreserveSig] int FindAll(int scope, nint condition, out nint found);
        [PreserveSig] int FindFirstBuildCache(int scope, nint condition, nint cacheRequest, out nint found);
        [PreserveSig] int FindAllBuildCache(int scope, nint condition, nint cacheRequest, out nint found);
        [PreserveSig] int BuildUpdatedCache(nint cacheRequest, out nint updatedElement);
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, out object? retVal);
        [PreserveSig] int GetCurrentPropertyValueEx(int propertyId, int ignoreDefaultValue, out object? retVal);
        [PreserveSig] int GetCachedPropertyValue(int propertyId, out object? retVal);
        [PreserveSig] int GetCachedPropertyValueEx(int propertyId, int ignoreDefaultValue, out object? retVal);
        [PreserveSig] int GetCurrentPatternAs(int patternId, ref Guid riid, out nint patternObject);
        [PreserveSig] int GetCachedPatternAs(int patternId, ref Guid riid, out nint patternObject);
        [PreserveSig] int GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? patternObject);
    }

    [ComImport]
    [Guid("32EBA289-3583-42C9-9C59-3B6D9A1E9B6A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationTextPattern
    {
        [PreserveSig] int RangeFromPoint(long pt, out nint range);
        [PreserveSig] int RangeFromChild(nint child, out nint range);
        [PreserveSig] int GetSelection([MarshalAs(UnmanagedType.Interface)] out IUIAutomationTextRangeArray? ranges);
    }

    [ComImport]
    [Guid("CE4AE76A-E717-4C98-81EA-47371D028EB6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationTextRangeArray
    {
        [PreserveSig] int get_Length(out int length);
        [PreserveSig] int GetElement(int index, [MarshalAs(UnmanagedType.Interface)] out IUIAutomationTextRange? element);
    }

    [ComImport]
    [Guid("A543CC6A-F4AE-494B-8239-C814481187A8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationTextRange
    {
        [PreserveSig] int Clone(out nint clonedRange);
        [PreserveSig] int Compare(nint range, out int areSame);
        [PreserveSig] int CompareEndpoints(int srcEndPoint, nint range, int targetEndPoint, out int compValue);
        [PreserveSig] int ExpandToEnclosingUnit(int textUnit);
        [PreserveSig] int FindAttribute(int attr, object val, int backward, out nint found);
        [PreserveSig] int FindText([MarshalAs(UnmanagedType.BStr)] string text, int backward, int ignoreCase, out nint found);
        [PreserveSig] int GetAttributeValue(int attr, out object? value);
        [PreserveSig] int GetBoundingRectangles(out nint boundingRects);
        [PreserveSig] int GetEnclosingElement(out nint enclosingElement);
        [PreserveSig] int GetText(int maxLength, [MarshalAs(UnmanagedType.BStr)] out string? text);
    }
}
