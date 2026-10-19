using System.Runtime.ExceptionServices;

namespace DocView.Browser.LegacyHost;

/// <summary>Фиксирует первую ошибку безопасности до её преобразования обратным вызовом COM в HRESULT. Наблюдаемое исключение может быть впоследствии обработано; это не классификация неустранимой ошибки.</summary>
internal static class LegacySecurityObservation60
{
    private static int recorded;

    internal static void OnFirstChance(object? sender, FirstChanceExceptionEventArgs args)
    {
        if (args.Exception.HResult != unchecked((int)0x8013150A)
            || Interlocked.CompareExchange(ref recorded, 1, 0) != 0) return;

        // Set the latch before logging: a security error in the logger must not recurse.
        LegacyHostFatal59.Record("FirstChanceSecurityObserved_NotNecessarilyFatal", args.Exception,
            Environment.StackTrace);
    }
}
