using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый локальный выбор вывода; фиксация не меняет импортированный источник и не публикует байты.</summary>
public sealed class LocalImageOutputRow(OutputSelectionItem source) : INotifyPropertyChanged
{
    private bool selected = true;
    private string name = source.Name.AutomaticBaseName;
    private string first = "1", last = source.Editing!.Pages.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private EditingOutputFormat format = source.Editing!.Format;
    private EditingColorMode color;
    private EditingAnnotationOutput annotations;
    /// <summary>Постоянный идентификатор импорта, а не архивный идентификатор.</summary>
    public Guid Id => source.CapturedFacts.ItemId;
    /// <summary>Локально отображаемая подпись источника, не попадающая в журналы.</summary>
    public string DisplayName => source.Name.RawDisplayName;
    /// <summary>Исследованное число страниц.</summary>
    public int PageCount => source.Editing!.Pages.Length;
    /// <summary>Явный выбор; отклонённые записи не удаляются неявно.</summary>
    public bool Selected { get => selected; set { selected = value; Changed(); } }
    /// <summary>Запрошенная основа имени вывода; платформа проверяет её и добавляет выбранное расширение.</summary>
    public string Name { get => name; set { name = value; Changed(); } }
    /// <summary>Первая страница явного включительного диапазона с отсчётом от единицы.</summary>
    public string FirstPage { get => first; set { first = value; Changed(); } }
    /// <summary>Последняя страница явного включительного диапазона.</summary>
    public string LastPage { get => last; set { last = value; Changed(); } }
    /// <summary>Независимый формат вывода.</summary>
    public EditingOutputFormat Format { get => format; set { format = value; Changed(); } }
    /// <summary>Намерение преобразования цвета собственным средством обработки.</summary>
    public EditingColorMode Color { get => color; set { color = value; Changed(); } }
    /// <summary>Явный выбор исходного слоя аннотаций; неподдерживаемая точность воспроизведения отклоняется при подготовке.</summary>
    public EditingAnnotationOutput Annotations { get => annotations; set { annotations = value; Changed(); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Фиксирует новый неизменяемый граф без изменения владельца источника.</summary>
    public OutputSelectionItem Capture()
    {
        bool validFirst = int.TryParse(first, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int start);
        bool validLast = int.TryParse(last, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int end);
        if (Selected && (!validFirst || !validLast || start < 1 || end < start || end > PageCount)) throw new ArgumentException("Invalid page range.");
        var graph = source.Editing! with
        {
            Format = format,
            Pages = source.Editing!.Pages.Select(page => page with { Color = color, AnnotationOutput = annotations }).ToImmutableArray()
        };
        return source with
        {
            IsSelected = selected, Editing = graph,
            Name = source.Name with { RawRequestedName = name, UseAutomaticName = false },
            PageChoice = OutputPageChoice.Selected,
            SelectedPageIds = selected ? graph.Pages.Skip(start - 1).Take(end - start + 1).Select(page => page.Id).ToImmutableArray() : []
        };
    }
}
