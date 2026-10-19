namespace DocView.Infrastructure;

/// <summary>Адаптер окружения текущего процесса; окружение пользователя, системы и HKCU не записывает.</summary>
public interface IManagementSessionEnvironment
{
    /// <summary>Читает одну явно выбранную переменную резидентного процесса.</summary>
    string? Read(string key);
    /// <summary>Меняет одну явно подтверждённую переменную резидентного процесса.</summary>
    void Write(string key, string? value);
}

/// <summary>Работает внутри резидентного процесса диагностического узла, а не консольного наблюдателя.</summary>
public sealed class ManagementSessionEnvironment : IManagementSessionEnvironment
{
    /// <inheritdoc />
    public string? Read(string key) => Environment.GetEnvironmentVariable(key, EnvironmentVariableTarget.Process);
    /// <inheritdoc />
    public void Write(string key, string? value) => Environment.SetEnvironmentVariable(key, value, EnvironmentVariableTarget.Process);
}

/// <summary>Явный запрос одной переменной; значения остаются только в текущем подтверждённом межпроцессном обмене.</summary>
public sealed record ManagementEnvironmentEdit(string Key, string? ExpectedValue, string? NewValue);
/// <summary>Отделённый результат только текущего наблюдения. Конфликт не перезаписывает значение другого редактора.</summary>
public sealed record ManagementEnvironmentResult(string Key, string? Value, string Code);
