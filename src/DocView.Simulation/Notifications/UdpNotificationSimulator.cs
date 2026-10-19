using System.Net;
using System.Net.Sockets;

namespace DocView.Simulation;

/// <summary>Одна явная передача в воспроизводимом сценарии стенда, включая неверные данные и намеренную потерю.</summary>
/// <remarks>Caller owns the bytes and must not modify them until replay completes. Delay is a one-shot test scenario delay.</remarks>
public sealed record SimulatedDatagram(ReadOnlyMemory<byte> Bytes, TimeSpan Delay = default, bool Drop = false);

/// <summary>Отправитель только стенда для неизменного протокола UDP; получателя SQL не регистрирует.</summary>
public static class UdpNotificationSimulator
{
    /// <summary>Воспроизводит не более 10000 пакетов в переданном порядке только на локальный адрес; повтор, перестановка и потеря явно заданы сценарием.</summary>
    /// <remarks>The caller awaits the task; this method owns/disposes its socket, honors cancellation and performs no retries.
    /// Delivery is best effort, just as production UDP; completion is not proof the receiver applied an update.</remarks>
    public static async Task ReplayAsync(IPEndPoint target, IReadOnlyList<SimulatedDatagram> script, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(script);
        if (target.AddressFamily != AddressFamily.InterNetwork || !IPAddress.IsLoopback(target.Address) || target.Port == 0)
            throw new ArgumentException("Simulator target must be a bound IPv4 loopback endpoint.", nameof(target));
        if (script.Count > 10_000) throw new ArgumentOutOfRangeException(nameof(script));
        foreach (var item in script)
            if (item is null || item.Bytes.Length > 65_507 || item.Delay < TimeSpan.Zero || item.Delay > TimeSpan.FromSeconds(30))
                throw new ArgumentException("Invalid simulator script.", nameof(script));
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        foreach (var item in script)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (item.Delay > TimeSpan.Zero) await Task.Delay(item.Delay, cancellationToken).ConfigureAwait(false);
            if (!item.Drop) await client.SendAsync(item.Bytes, target, cancellationToken).ConfigureAwait(false);
        }
    }
}
