// A-owned integration file: src/DocView.Presentation.Wpf/MainWindow/MainWindow.MenuConsumers60.cs
// Base A 3139fc5f347fca9eb04d6e212d7e81485a1fe4c9; new file, no existing blob replaced.
namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    partial void BindMenuConsumerPorts60(MenuConsumerPorts60 ports)
    {
        ports.HttpLink = id => CaptureDocumentHttpLink60(id);
        ports.WorkMembership = CaptureWorkMembership60;
        ports.PlaceInWork = OpenCapturedWorkPlacement60Async;
        ports.EndWork = EndCapturedWork60Async;
        ports.OpenFiles = OpenCapturedFiles60Async;
        ports.FileProperties = ShowCapturedFileProperties60Async;
    }
}
