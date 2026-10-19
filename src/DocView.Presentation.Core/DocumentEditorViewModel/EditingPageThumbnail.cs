using System.ComponentModel;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Одна отображаемая миниатюра редактора, связанная с постоянным идентификатором черновика, не с исходным файлом или подтверждением сохранения.</summary>
/// <remarks>The owning editor creates at most128 rows for a viewport. Pixels are borrowed immutable data;
/// the View owns its WPF/Avalonia display copy. Offscreen/invalidation releases the reference. The current
/// predicate rejects physical page changes and authority loss before their notification reaches this presentation context.</remarks>
public sealed class EditingPageThumbnail : INotifyPropertyChanged
{
    private Func<bool> current;
    private PageFrame? frame;
    private string error = "";
    /// <summary>Постоянный идентификатор страницы черновика для выбора даже после перестановки страниц.</summary>
    public Guid Page { get; }
    /// <summary>Позиция в зафиксированном графе редактора с единицы, включая исключённые строки.</summary>
    public int PageNumber { get; private set; }
    /// <summary>Исключённые страницы сохраняют выбираемую строку метаданных для восстановления, но не запрашивают пиксели.</summary>
    public bool IsIncluded { get; private set; }
    /// <summary>Заимствованный неизменяемый кадр только пока область просмотра, версия и полномочия остаются текущими.</summary>
    public PageFrame? Frame => current() ? frame : null;
    /// <summary>Безопасная ошибка страницы; без сообщений декодера, путей источника и содержимого аннотаций.</summary>
    public string Error => current() ? error : "";
    /// <summary>Доступный текст различает исключённые, сброшенные, ожидающие, успешные и неудачные строки.</summary>
    public string AccessibleDescription => !current() ? "Миниатюра устарела." : !IsIncluded ? "Страница исключена." :
        Frame is not null ? $"Миниатюра страницы {PageNumber} загружена" : error.Length > 0 ? error : $"Миниатюра страницы {PageNumber} загружается";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    internal EditingPageThumbnail(Guid page, int pageNumber, bool included, Func<bool> current)
    { Page = page; PageNumber = pageNumber; IsIncluded = included; this.current = current; }
    internal void Rebind(int number, bool included, Func<bool> isCurrent)
    { PageNumber = number; IsIncluded = included; current = isCurrent; PropertyChanged?.Invoke(this, new(null)); }

    /// <summary>Вызывается только в контексте представления редактора; null освобождает показанные пиксели независимо от вытеснения из кэша.</summary>
    internal void Apply(PageFrame? value, string failure = "")
    { if (ReferenceEquals(frame, value) && error == failure) return; frame = value; error = failure; PropertyChanged?.Invoke(this, new(null)); }
}
