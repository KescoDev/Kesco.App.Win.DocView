namespace DocView.Domain;

/// <summary>Явные отмеченные параметры вывода черновика; null сохраняет предыдущее значение.</summary>
/// <remarks>Used by the editor's Apply dialog and later output-plan workflows. These are metadata intents,
/// not native capability/fidelity proofs, signature changes, file preparation or database persistence.</remarks>
public sealed record EditingOutputOptions(EditingColorMode? Color = null, EditingAnnotationOutput? Annotations = null,
    EditingStampOutput? Stamps = null, EditingOutputFormat? Format = null)
{
    /// <summary>Хотя бы одно поле страницы требует явных включённых целевых страниц.</summary>
    public bool HasPageChoices => Color is not null || Annotations is not null || Stamps is not null;
    /// <summary>Признак фактической отметки поля пользователем; пустой диалог не выполняет Apply.</summary>
    public bool HasChoices => HasPageChoices || Format is not null;
    /// <summary>Отклоняет неверное перечисление и пустой выбор до формирования изменений страницы и формата.</summary>
    public void Validate()
    {
        if (!HasChoices || Color is { } color && !Enum.IsDefined(color) || Annotations is { } notes && !Enum.IsDefined(notes) ||
            Stamps is { } stamps && !Enum.IsDefined(stamps) || Format is { } format && !Enum.IsDefined(format))
            throw new ArgumentException("Invalid output options.");
    }
}

/// <summary>Атомарные отмеченные настройки вывода в той же истории, что страницы и правки аннотаций.</summary>
public sealed partial class DocumentEditingState
{
    /// <summary>Применяет все отмеченные поля и формат документа одним проверенным общим действием истории.</summary>
    /// <remarks>Application has already checked current access/revision. Unknown/excluded/duplicate targets,
    /// invalid choices or any invalid final page reject the complete batch before Record changes anything.
    /// Explicit colour applies even to a grayscale source (DIV-116); encoding remains the native writer's job.</remarks>
    public bool ApplyOutputOptions(IEnumerable<Guid> targets, EditingOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(targets); ArgumentNullException.ThrowIfNull(options); options.Validate();
        var selected = targets.Take(MaximumPages + 1).ToArray();
        if (options.HasPageChoices && selected.Length == 0) throw new ArgumentException("Output options need page targets.", nameof(targets));
        return ChangePages(selected, page => page with
        {
            Color = options.Color ?? page.Color,
            AnnotationOutput = options.Annotations ?? page.AnnotationOutput,
            StampOutput = options.Stamps ?? page.StampOutput
        },
            includedOnly: true, afterFormat: options.Format);
    }
}
