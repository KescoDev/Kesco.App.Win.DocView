using System.Buffers.Binary;
using System.Text.Json;

namespace DocView.Browser.Contracts;

/// <summary>Закрытый протокол родителя и узла браузера; сообщения не используются как журнал и внешний HTTP API.</summary>
/// <remarks>One owned stdio writer per direction. Each frame is bounded before allocation and callers own streams.
/// Cancellation terminates a partial frame's transport; it must not be reused for a subsequent command.</remarks>
public static class BrowserProtocol
{
    // Private IPC JSON is never HTML or executable script. UTF-8 avoids inflating Cyrillic search input
    // sixfold; the same strict byte/depth limits still apply. Browser JavaScript uses a separate safe serializer.
    private static readonly JsonSerializerOptions WriteOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    /// <summary>Версия передачи, независимая от общедоступной версии обратного вызова приложения и веб-формы.</summary>
    public const int Version = 2;
    /// <summary>Максимальный размер сериализованных начальных данных, команды или события без четырёхбайтового префикса с порядком от младшего байта.</summary>
    public const int MaxBytes = 16 * 1024;
    /// <summary>Читает один пакет, возвращая null только при чистом завершении потока до заголовка.</summary>
    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken cancellationToken) where T : class
    {
        byte[] header = new byte[4];
        int first = await stream.ReadAsync(header.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
        if (first == 0) return null;
        await stream.ReadExactlyAsync(header.AsMemory(1), cancellationToken).ConfigureAwait(false);
        int count = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (count is < 1 or > MaxBytes) throw new InvalidDataException("Invalid browser frame size.");
        byte[] payload = new byte[count];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 8 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid browser envelope.");
        RejectDuplicateMembers(document.RootElement);
        return document.RootElement.Deserialize<T>(new JsonSerializerOptions
        {
            MaxDepth = 8,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        })
            ?? throw new InvalidDataException("Invalid browser frame.");
    }
    /// <summary>Закрытые оболочки остаются однозначными и для вложенных начальных данных и предложений; глубина и байты JSON уже ограничены.</summary>
    private static void RejectDuplicateMembers(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            { if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate browser member."); RejectDuplicateMembers(property.Value); }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateMembers(item);
    }
    /// <summary>Сериализует один ограниченный пакет. Отменённая запись аннулирует транспорт вызывающей стороны.</summary>
    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken cancellationToken)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value, WriteOptions);
        if (payload.Length is < 1 or > MaxBytes) throw new InvalidDataException("Browser frame exceeds its bound.");
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Только разрешённые команды родителя; произвольные команды сценария, файловой системы, БД и запуска отсутствуют.</summary>
public enum BrowserCommandKind
{
    /// <summary>Прикрепляет один браузер к проверенному системному родительскому окну приложения.</summary>
    Open,
    /// <summary>Загружает разрешённый адрес основного фрейма с необязательными зафиксированными начальными данными выбора.</summary>
    Navigate,
    /// <summary>Применяет текущие размеры видимой области владельца в физических пикселях.</summary>
    Resize,
    /// <summary>Передаёт клавиатурный фокус системному элементу формы.</summary>
    Focus,
    /// <summary>Доставляет безопасное подтверждение выбора слоя приложения без рекурсивного подтверждения узла.</summary>
    SelectionReply,
    /// <summary>Закрывает принадлежащее владельцу представление и дожидается освобождения его системных ресурсов.</summary>
    Close,
    /// <summary>Передаёт общее состояние ожидания приложения его дочернему системному окну без изменения навигации.</summary>
    DesktopCursor
}
/// <summary>Конечное состояние браузера; сообщения намеренно не содержат URL, названия и содержимое страниц.</summary>
public enum BrowserState
{
    /// <summary>Инициализация движка либо команда вне навигации завершена.</summary>
    Ready,
    /// <summary>Разрешённый основной фрейм загружен; сохранение формы этим не подтверждается.</summary>
    Loaded,
    /// <summary>Операция браузера отклонена настроенными правилами источников или действий.</summary>
    Blocked,
    /// <summary>Принадлежащий владельцу браузер или переход завершился ошибкой с безопасным кодом.</summary>
    Failed,
    /// <summary>Представление браузера закрыто.</summary>
    Closed,
    /// <summary>Безопасный ход запуска; не подтверждает команду Open и не даёт полномочий навигации и выбора.</summary>
    Starting
}

/// <summary>Начальные данные доступа доставляются только точному разрешённому источнику основного фрейма.</summary>
public sealed record BrowserBootstrap(Guid SessionId, string CallbackUri, string Capability, string Origin, BrowserLookupIntent? Intent = null,
    bool CookieResponseOnly = false)
{
    /// <summary>Предотвращает случайное раскрытие через автоматически созданное форматирование записи.</summary>
    public override string ToString() => $"BrowserBootstrap({SessionId})";
    /// <summary>Проверяет общедоступный маршрут слушателя и структуру доступа, не трактуя контекст БД.</summary>
    public void Validate()
    {
        if (CookieResponseOnly)
        {
            if (SessionId == Guid.Empty || Capability is null || Capability.Length != 64 || !Capability.All(Uri.IsHexDigit)
                || !BrowserOrigins.IsOrigin(Origin) || CallbackUri != "" || Intent is null)
                throw new InvalidDataException("Invalid cookie selector session.");
            Intent.Validate(); return;
        }
        if (SessionId == Guid.Empty || Capability is null || Capability.Length != 64 || !Capability.All(Uri.IsHexDigit) ||
           !Uri.TryCreate(CallbackUri, UriKind.Absolute, out var callback) || callback.Scheme != "http" ||
           callback.Host != "127.0.0.1" || callback.Port is < 1024 or > 65535 || callback.UserInfo.Length != 0 ||
           callback.Query.Length != 0 || callback.Fragment.Length != 0 ||
           callback.AbsolutePath != $"/docview/v1/sessions/{SessionId:D}" || !BrowserOrigins.IsOrigin(Origin))
            throw new InvalidDataException("Invalid browser bootstrap.");
        Intent?.Validate();
    }
}

/// <summary>Подсказки отображения выбора, зафиксированные приложением; не разрешают идентификаторы и не меняют сеанс слоя приложения.</summary>
/// <remarks>Query is original user input, not SQL or executable JavaScript. Employee message-party/list purpose
/// preserves the source chooser intent. Real production pages must adopt this explicit bootstrap contract.</remarks>
public sealed record BrowserLookupIntent(string Kind, bool Multiple, string Query, bool MessageParties = false, bool SecondList = false)
{
    /// <summary>Отклоняет неподдерживаемые виды, чрезмерный ввод и противоречивые подсказки выбора.</summary>
    public void Validate()
    {
        if (Kind is not ("person" or "employee") || Query is null || Query.Length > 4000 ||
           Kind == "person" && (MessageParties || SecondList) || SecondList && !MessageParties)
            throw new InvalidDataException("Invalid browser lookup intent.");
    }
    /// <summary>Исключает пользовательский поисковый текст из диагностики.</summary>
    public override string ToString() => $"BrowserLookupIntent({Kind}, multiple={Multiple})";
}

/// <summary>Транспортный запрос, зафиксированный адаптером WPF, а не предоставленный веб-страницей.</summary>
public sealed record BrowserCommand(int Version, Guid Id, BrowserCommandKind Kind, long ParentHandle = 0,
    int ParentProcessId = 0, int Width = 1, int Height = 1, string[]? Origins = null, string? Address = null,
    BrowserBootstrap? Bootstrap = null, EmbeddedSelectionReply? SelectionReply = null, bool? DesktopWaiting = null)
{
    /// <summary>Безопасное представление исключает параметры перехода и возможность доступа.</summary>
    public override string ToString() => $"BrowserCommand({Id}, {Kind})";
    /// <summary>Обеспечивает основные системные и транспортные ограничения; узел независимо проверяет принадлежность родительского HWND процессу.</summary>
    public void Validate()
    {
        if (Version != BrowserProtocol.Version || Id == Guid.Empty || !Enum.IsDefined(Kind) ||
            Width is < 1 or > 16384 || Height is < 1 or > 16384) throw new InvalidDataException("Invalid browser command.");
        if (Kind == BrowserCommandKind.Open && (ParentHandle <= 0 || ParentProcessId <= 0 || Origins is null ||
            Origins.Length is < 1 or > 16 || Origins.Any(x => !BrowserOrigins.IsOrigin(x))))
            throw new InvalidDataException("Invalid browser owner/origins.");
        if (Kind == BrowserCommandKind.Navigate && (Address is null || Address.Length > 4096 ||
            !Uri.TryCreate(Address, UriKind.Absolute, out var uri) || !BrowserOrigins.IsHttp(uri)))
            throw new InvalidDataException("Invalid browser address.");
        Bootstrap?.Validate();
        if (Kind == BrowserCommandKind.SelectionReply) { if (SelectionReply is null) throw new InvalidDataException("Missing selection reply."); SelectionReply.Validate(); }
        if ((Kind == BrowserCommandKind.DesktopCursor) != (DesktopWaiting is not null)) throw new InvalidDataException("Invalid desktop cursor projection.");
    }
}

/// <summary>Подтверждение узла или событие состояния. Пустой идентификатор команды означает незапрошенное безопасное событие состояния.</summary>
public sealed record BrowserNotice(int Version, Guid CommandId, BrowserState State, string? Code = null, EmbeddedSelectionProposal? Selection = null,
    Guid NavigationId = default, BrowserDiagnostic? Diagnostic = null, BrowserExternalLink59? ExternalLink = null)
{
    /// <summary>Отклоняет неизвестные версии и состояния и чрезмерный диагностический текст до представления.</summary>
    public void Validate()
    {
        if (Version != BrowserProtocol.Version || !Enum.IsDefined(State) || Code?.Length > 64 ||
            Code is not null && !Code.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-'))
            throw new InvalidDataException("Invalid browser notice.");
        Selection?.Validate();
        Diagnostic?.Validate();
        if (ExternalLink is not null)
        {
            _ = ExternalLink.Validate();
            if (CommandId != Guid.Empty || Selection is not null || Diagnostic is not null || State != BrowserState.Ready)
                throw new InvalidDataException("Invalid external link envelope.");
        }
    }
    /// <summary>Диагностический текст намеренно исключает возможность доступа предложения и выбранные значения.</summary>
    public override string ToString() => $"BrowserNotice({CommandId}, {State}, {Code})";
}

/// <summary>Ограниченное предложение браузерного канала. Фактический источник фрейма задаёт CEF, а не JSON страницы.</summary>
public sealed record EmbeddedSelectionProposal(Guid MessageId, Guid SessionId, string Capability, string Origin,
    string Action, string Kind, int[] Ids)
{
    /// <summary>Проверяет структуру передачи; слой приложения отдельно проверяет доступные для выбора идентификаторы и права.</summary>
    public void Validate()
    {
        if (MessageId == Guid.Empty || SessionId == Guid.Empty || Capability is null || Capability.Length != 64 ||
            !Capability.All(Uri.IsHexDigit) || !BrowserOrigins.IsOrigin(Origin) || Action is not ("result" or "cancel") ||
            Kind is not ("person" or "employee") || Ids is null || Ids.Length > 100 ||
            Ids.Any(x => x <= 0) || Ids.Distinct().Count() != Ids.Length || Action == "cancel" && Ids.Length != 0)
            throw new InvalidDataException("Invalid native selection proposal.");
    }
    /// <summary>Предотвращает раскрытие возможности доступа и выбора через автоматически созданное форматирование записи.</summary>
    public override string ToString() => $"EmbeddedSelectionProposal({MessageId}, {SessionId})";
    /// <summary>Строго разбирает небольшую строку JSON из CefSharp.PostMessage, отклоняя неизвестные и повторные поля.</summary>
    public static EmbeddedSelectionProposal Parse(string json, string actualOrigin)
    {
        if (json.Length > BrowserProtocol.MaxBytes || System.Text.Encoding.UTF8.GetByteCount(json) > BrowserProtocol.MaxBytes)
            throw new InvalidDataException("Native selection exceeds its bound.");
        using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
        var root = parsed.RootElement; if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid native selection.");
        var allowed = new HashSet<string>(["type", "version", "messageId", "sessionId", "capability", "action", "kind", "ids"], StringComparer.Ordinal);
        foreach (var field in root.EnumerateObject()) if (!allowed.Remove(field.Name)) throw new InvalidDataException("Invalid native selection field.");
        if (allowed.Count != 0 || root.GetProperty("type").GetString() != "docview-selection" || root.GetProperty("version").GetInt32() != 1)
            throw new InvalidDataException("Invalid native selection version.");
        var ids = root.GetProperty("ids"); if (ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() > 100)
            throw new InvalidDataException("Invalid native selection IDs.");
        var result = new EmbeddedSelectionProposal(root.GetProperty("messageId").GetGuid(), root.GetProperty("sessionId").GetGuid(),
            root.GetProperty("capability").GetString()!, actualOrigin, root.GetProperty("action").GetString()!,
            root.GetProperty("kind").GetString()!, ids.EnumerateArray().Select(x => x.GetInt32()).ToArray());
        result.Validate(); return result;
    }
}

/// <summary>Безопасное подтверждение браузерного канала; состояние и код не содержат данных документа и диагностики БД.</summary>
public sealed record EmbeddedSelectionReply(Guid MessageId, Guid SessionId, string State, string? Code = null)
{
    /// <summary>Веб-страница получает только общедоступное состояние протокола и ограниченные безопасные коды ошибок.</summary>
    public void Validate()
    {
        if (MessageId == Guid.Empty || SessionId == Guid.Empty || State is not ("pending" or "completed" or "cancelled" or "expired") ||
            Code?.Length > 64 || Code is not null && !Code.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-'))
            throw new InvalidDataException("Invalid native selection reply.");
    }
}

/// <summary>Чистые правила источников, общие для узла браузера и клиента WPF; не дают полномочий документа и БД.</summary>
public static class BrowserOrigins
{
    /// <summary>Необязательное настроенное ограничение навигации; отключено для разрешённого пользователем доменного стенда.</summary>
    public static bool EnforceNavigationOrigins => string.Equals(
        Environment.GetEnvironmentVariable("DOCVIEW_BROWSER_ENFORCE_ORIGINS"), "true", StringComparison.OrdinalIgnoreCase);
    /// <summary>По умолчанию разрешает обычные переходы HTTP(S) без требования списка разрешений.</summary>
    public static bool AllowsNavigation(string address, IReadOnlySet<string> origins) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && IsHttp(uri) &&
        (!EnforceNavigationOrigins || origins.Contains(Origin(uri)));
    /// <summary>Только HTTP(S), без встроенных учётных данных и фрагмента.</summary>
    public static bool IsHttp(Uri uri) => uri.IsAbsoluteUri && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;
    /// <summary>Канонический идентификатор схемы, узла и порта без любого пути и запроса.</summary>
    public static string Origin(Uri uri) => uri.GetLeftPart(UriPartial.Authority);
    /// <summary>Настроенный источник должен быть точным и каноническим, без шаблона и произвольного пути.</summary>
    public static bool IsOrigin(string? value) => value is not null && value.Length <= 512 &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && IsHttp(uri) && uri.AbsolutePath == "/" &&
        uri.Query.Length == 0 && uri.Fragment.Length == 0 && Origin(uri) == value;
    /// <summary>Разрешает только адреса HTTP(S) из зафиксированного набора источников.</summary>
    public static bool Allows(string address, IReadOnlySet<string> origins) =>
        address.Length <= 4096 && Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        IsHttp(uri) && origins.Contains(Origin(uri));
}
