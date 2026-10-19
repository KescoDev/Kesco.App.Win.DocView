using System.Diagnostics;

namespace DocView.Infrastructure;

/// <summary>Разделяет общедоступный запрос интерфейса с консолью и закрытый процесс наблюдателя.</summary>
public sealed record ManagementConsoleLaunch(bool OpenConsole, bool ObserverOnly, string[] ApplicationArguments)
{
    /// <summary>Внутренний маршрут процесса. Общедоступный --console не должен попадать на этот маршрут.</summary>
    public const string ObserverArgument = "--management-console-observer";

    /// <summary>Удаляет только общедоступный переключатель, сохраняя обычные аргументы документа и запуска.</summary>
    public static ManagementConsoleLaunch Parse(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 1 && arguments[0].Equals(ObserverArgument, StringComparison.OrdinalIgnoreCase))
            return new(false, true, []);
        var remaining = new List<string>();
        bool open = false;
        foreach (string argument in arguments)
        {
            if (argument.Equals(ObserverArgument, StringComparison.OrdinalIgnoreCase) ||
                argument.StartsWith(ObserverArgument + "=", StringComparison.OrdinalIgnoreCase))
                throw new StartupOptionException("ManagementObserverArgumentsInvalid");
            if (argument.Equals("--console", StringComparison.OrdinalIgnoreCase))
            {
                if (open) throw new StartupOptionException("LaunchOptionDuplicate");
                open = true;
            }
            else if (argument.StartsWith("--console=", StringComparison.OrdinalIgnoreCase))
                throw new StartupOptionException("ManagementConsoleOptionInvalid");
            else remaining.Add(argument);
        }
        return new(open, false, remaining.ToArray());
    }

    /// <summary>Запускает отдельного наблюдателя без передачи аргументов документа и перезапуска служб. Освобождение возвращённого дескриптора не завершает наблюдателя и резидентный процесс.</summary>
    public static Process StartObserver(string executablePath)
        => Process.Start(CreateObserverStartInfo(executablePath))
            ?? throw new InvalidOperationException("ManagementObserverStartFailed");

    /// <summary>Строит вызов отдельного исполняемого файла без объединения команд оболочки.</summary>
    public static ProcessStartInfo CreateObserverStartInfo(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        var start = new ProcessStartInfo(executablePath) { UseShellExecute = false, CreateNoWindow = false };
        start.ArgumentList.Add(ObserverArgument);
        return start;
    }
}
