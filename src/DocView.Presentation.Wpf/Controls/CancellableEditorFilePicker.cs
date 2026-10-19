using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DocView.Presentation.Wpf;

/// <summary>Явный современный выбор файлов Windows с событийной отменой собственных системных диалогов в ограниченной области.</summary>
/// <remarks>Called only on the editor's UI thread for user interaction, never for file processing or async
/// synchronization. The caller supplies the finite deadline. One process/thread-filtered hook observes
/// only this owner's #32770 dialog chain; no unrelated foreground windows are inspected/closed. Native
/// shell responsiveness remains external, so GUI acceptance also requires an independent supervisor.
/// The scope releases its hook, callback root and pending Dispatcher cancellation before returning.</remarks>
internal static class CancellableEditorFilePicker
{
    internal static string? Select(Window owner, CancellationToken token, string title = "Добавить страницы из файла")
        => Show(owner, token, () =>
        {
            var picker = new OpenFileDialog
            {
                Title = title, Multiselect = false, CheckFileExists = true,
                Filter = "Изображения и документы|*.tif;*.tiff;*.pdf;*.jpg;*.jpeg;*.png;*.bmp|TIFF/PDF|*.tif;*.tiff;*.pdf|Все файлы|*.*"
            };
            return picker.ShowDialog(owner) == true ? picker.FileName : null;
        });

    internal static string? SelectFolder(Window owner, CancellationToken token, string currentPath)
        => Show(owner, token, () =>
        {
            var picker = new OpenFolderDialog { Title = "Выберите папку назначения", Multiselect = false };
            // InitialDirectory — только подсказка оболочке; проверка остаётся в модели вывода.
            if (!string.IsNullOrWhiteSpace(currentPath)) picker.InitialDirectory = currentPath;
            return picker.ShowDialog(owner) == true ? picker.FolderName : null;
        });

    internal static string? SaveReport(Window owner, CancellationToken token)
        => Show(owner, token, () =>
        {
            var picker = new SaveFileDialog { Title = "Сохранить JSON отчёт", Filter = "JSON отчёт|*.json",
                DefaultExt = ".json", FileName = "DocView-report.json", AddExtension = true,
                CheckPathExists = true, OverwritePrompt = true };
            return picker.ShowDialog(owner) == true ? picker.FileName : null;
        });

    private static string? Show(Window owner, CancellationToken token, Func<string?> choose)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        var ownerHandle = new WindowInteropHelper(owner).EnsureHandle();
        IntPtr dialog = IntPtr.Zero; int finished = 0;
        DispatcherOperation? cancelDispatch = null;
        void Cancel()
        {
            if (Volatile.Read(ref finished) != 0 || !token.IsCancellationRequested) return;
            var current = dialog != IntPtr.Zero ? dialog : GetWindow(ownerHandle, 6);
            if (!IsDialog(current, ownerHandle)) return;
            // Закрываем ограниченное дочернее системное окно проверки до владеющего им окна выбора; произвольные окна не обходим.
            var chain = new List<IntPtr> { current };
            for (int depth = 0; depth < 4; depth++)
            {
                var child = GetWindow(current, 6); if (!IsDialog(child, current)) break;
                chain.Add(child); current = child;
            }
            for (int index = chain.Count - 1; index >= 0; index--) PostMessage(chain[index], 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
        WinEvent callback = (_, _, handle, objectId, childId, _, _) =>
        {
            try
            {
                if (Volatile.Read(ref finished) != 0 || objectId != 0 || childId != 0) return;
                if (IsDialog(handle, ownerHandle)) dialog = handle;
                Cancel();
            }
            catch { /* Обратный вызов взаимодействия не должен раскручивать стек через ОС; вызывающий всё равно наблюдает конечный запрос. */ }
        };
        var callbackRoot = GCHandle.Alloc(callback); IntPtr hook = IntPtr.Zero;
        try
        {
            hook = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, callback, (uint)Environment.ProcessId, GetCurrentThreadId(), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            using var cancellation = token.Register(() =>
            {
                if (Volatile.Read(ref finished) == 0) cancelDispatch = owner.Dispatcher.InvokeAsync(Cancel, DispatcherPriority.Send);
            });
            token.ThrowIfCancellationRequested();
            var path = choose(); token.ThrowIfCancellationRequested();
            return path;
        }
        finally
        {
            Volatile.Write(ref finished, 1); cancelDispatch?.Abort();
            if (hook != IntPtr.Zero) UnhookWinEvent(hook); callbackRoot.Free();
        }
    }
    private static bool IsDialog(IntPtr handle, IntPtr owner)
    {
        if (handle == IntPtr.Zero || handle == owner || GetWindow(handle, 4) != owner) return false;
        var name = new StringBuilder(32); return GetClassName(handle, name, name.Capacity) > 0 && name.ToString() == "#32770";
    }
    private delegate void WinEvent(IntPtr hook, uint @event, IntPtr window, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWinEventHook(uint minimum, uint maximum, IntPtr module, WinEvent callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int maximum);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
