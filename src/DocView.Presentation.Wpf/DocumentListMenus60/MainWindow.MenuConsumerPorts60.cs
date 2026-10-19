namespace DocView.Presentation.Wpf;

/// <summary>Передаёт вызов допущенному состоянию владельца. Фиксация не выполняет чтения и изменения.</summary>
internal sealed class MenuConsumerPorts60
{
    internal Func<int, string?>? HttpLink { get; set; }
    internal Func<int, bool?>? WorkMembership { get; set; }
    internal Func<IReadOnlyList<int>, Func<bool>, Task>? PlaceInWork { get; set; }
    internal Func<IReadOnlyList<int>, Func<bool>, Task>? EndWork { get; set; }
    internal Func<IReadOnlyList<string>, Func<bool>, Task>? OpenFiles { get; set; }
    internal Func<string, Func<bool>, Task>? FileProperties { get; set; }
}

internal sealed partial class MainWindow
{
    // The exact A-owned implementation is supplied in the integration handoff, not copied into B's branch.
    partial void BindMenuConsumerPorts60(MenuConsumerPorts60 ports);
    private MenuConsumerPorts60 CaptureMenuConsumerPorts60()
    {
        var ports = new MenuConsumerPorts60(); BindMenuConsumerPorts60(ports); return ports;
    }
}
