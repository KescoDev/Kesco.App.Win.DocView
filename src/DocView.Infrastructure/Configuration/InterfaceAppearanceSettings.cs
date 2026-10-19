using System.Text.Json;
using System.Text.Json.Nodes;

namespace DocView.Infrastructure;

/// <summary>Локальное оформление приложения, намеренно независимое от SQL-настроек оператора.</summary>
public enum InterfaceVariant { Legacy, Light, Dark }

/// <summary>Читает и атомарно обновляет только UserInterface.Variant в appsettings.json исполняемого файла.</summary>
/// <remarks>Unknown/missing startup values fall back to Legacy. Saves refuse malformed/oversized existing files,
/// preserve other JSON properties, and publish only after the temporary file has been flushed.</remarks>
public static class InterfaceAppearanceSettings
{
    private const int MaximumBytes = 65536;
    private static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Загружает ограниченную локальную настройку, сохраняя Legacy при недоступной и неверной конфигурации.</summary>
    public static InterfaceVariant Load(string path)
    {
        try
        {
            var root = Read(path);
            string? value = root["UserInterface"]?["Variant"]?.GetValue<string>();
            return Parse(value);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        { return InterfaceVariant.Legacy; }
    }

    /// <summary>Принимает только именованные варианты; числовые значения перечисления не являются именами конфигурации.</summary>
    public static InterfaceVariant Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    { "light" => InterfaceVariant.Light, "dark" => InterfaceVariant.Dark, _ => InterfaceVariant.Legacy };

    /// <summary>Записывает выбранный вариант без замены посторонних настроек; ошибка сохраняет текущий файл.</summary>
    public static void Save(string path, InterfaceVariant variant)
    {
        if (!Enum.IsDefined(variant)) throw new ArgumentOutOfRangeException(nameof(variant));
        path = Path.GetFullPath(path);
        var root = Read(path);
        if (root["UserInterface"] is not null and not JsonObject) throw new InvalidDataException("InvalidUserInterfaceSettings");
        var section = root["UserInterface"] as JsonObject ?? new JsonObject();
        if (root["UserInterface"] is null) root["UserInterface"] = section;
        section["Variant"] = variant.ToString();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(root, new JsonSerializerOptions { WriteIndented = true });
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("InterfaceSettingsLimit");
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(flushToDisk: true); }
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static JsonObject Read(string path)
    {
        if (!File.Exists(path)) return new JsonObject();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumBytes) throw new InvalidDataException("InterfaceSettingsLimit");
        return JsonNode.Parse(stream, documentOptions: ReadOptions) as JsonObject ?? throw new InvalidDataException("InvalidInterfaceSettings");
    }
}
