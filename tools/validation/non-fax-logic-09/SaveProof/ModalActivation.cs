using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Automation;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task RunOwnedModalActivationAsync(Window main)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var type = main.GetType();
        await using var launches = new LegacyLaunchDispatcher((command, token) => main.Dispatcher.InvokeAsync(() =>
            (Task<LegacyLaunchReceipt>)type.GetMethod("ExecuteLegacyLaunchAsync", Internal)!.Invoke(main, [command, token])!).Task.Unwrap(),
            NullLogger<LegacyLaunchDispatcher>.Instance);
        Guid invocation = Guid.NewGuid();
        await using var pipe = WindowsLaunchIpc.TryStart(AppContext.BaseDirectory, launches.Submit, NullLogger.Instance, invocation)
            ?? throw new InvalidOperationException("OwnModalInvocationElectionFailed");
        launches.MarkReady();
        main.Activate(); ModalSetForeground(new WindowInteropHelper(main).Handle);
        await CommandReadyAsync(() => ModalForeground() == new WindowInteropHelper(main).Handle);
        var opening = InvokeRegisteredMenuAsync(main, "Menu.DiskFolder");
        nint modal = 0;
        try
        {
            await CommandReadyAsync(() => (modal = OwnModal()) != 0);
            nint handle = modal;
            ModalSetForeground(handle); await CommandReadyAsync(() => ModalForeground() == handle);
            var request = LegacyLaunchDecoder.Decode("");
            var admitted = await WindowsLaunchIpc.ForwardAsync(AppContext.BaseDirectory, request, deadline.Token, syntheticInvocation: invocation);
            var executed = await launches.CompletionAsync(request.RequestId).WaitAsync(deadline.Token);
            CheckCommand(admitted.Outcome == LegacyLaunchOutcome.Queued && executed.Outcome == LegacyLaunchOutcome.Completed && ModalForeground() == handle,
                "ActualMainRegisteredFolderModalAndAuthenticatedActivateKeepOwnedModalForeground");
        }
        finally
        {
            if (modal == 0) modal = OwnModal();
            if (modal != 0) ModalPostMessage(modal, 0x0010, 0, 0);
            if (modal != 0) await opening.WaitAsync(deadline.Token);
        }
        CheckCommand(main.IsVisible && OwnModal() == 0, "ActualNativeFolderModalCancelPreservesMainAndStartsNoFolderFactory");
        nint OwnModal()
        {
            nint found = 0;
            ModalEnumWindows((window, _) =>
            {
                ModalProcess(window, out uint process);
                if (process != Environment.ProcessId || !ModalVisible(window) || !ModalEnabled(window)) return true;
                var name = new System.Text.StringBuilder(256); ModalClass(window, name, name.Capacity);
                if (name.ToString() != "#32770") return true;
                nint owner = window;
                for (int depth = 0; depth < 8 && owner != 0; depth++)
                {
                    owner = ModalOwner(owner, 4);
                    if (owner == new WindowInteropHelper(main).Handle) { found = window; return false; }
                }
                return true;
            }, 0);
            return found;
        }
    }
    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] private static extern nint ModalForeground();
    [DllImport("user32.dll", EntryPoint = "GetWindow")] private static extern nint ModalOwner(nint window, uint command);
    private delegate bool ModalEnum(nint window, nint argument);
    [DllImport("user32.dll", EntryPoint = "EnumWindows")] private static extern bool ModalEnumWindows(ModalEnum callback, nint argument);
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] private static extern uint ModalProcess(nint window, out uint process);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)] private static extern int ModalClass(nint window, System.Text.StringBuilder name, int capacity);
    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")] private static extern bool ModalSetForeground(nint window);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool ModalPostMessage(nint window, uint message, nint wparam, nint lparam);
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")] private static extern bool ModalVisible(nint window);
    [DllImport("user32.dll", EntryPoint = "IsWindowEnabled")] private static extern bool ModalEnabled(nint window);
}
