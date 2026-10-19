namespace DocView.Imaging.Contracts;

/// <summary>Ограниченные причины поддержки вывода средствами формата; без пути, содержимого и сообщения кодека.</summary>
public enum NativeOutputRefusal
{
    /// <summary>Прежняя проверка поддержки не даёт более узкой классификации.</summary>
    Unspecified,
    /// <summary>Прежнее преобразование целого битмапа превысило бы предел выделения памяти страницы.</summary>
    RasterPageBudget,
    /// <summary>Прежний удерживаемый граф изображений PDF превысил бы общий предел выделения памяти.</summary>
    RasterDocumentBudget,
    /// <summary>Тег TIFF не имеет допустимого сопоставления PDF без потерь.</summary>
    TiffMetadata,
    /// <summary>Физическая плотность отсутствует или не поддерживается.</summary>
    PhysicalGeometry,
    /// <summary>Потоковый путь не может отбрасывать и приблизительно воспроизводить сохранённые слои.</summary>
    RetainedLayers,
    /// <summary>Ограниченный декодер отсчётов TIFF не может представить источник без потерь.</summary>
    TiffSamples,
    /// <summary>Достигнут закрытый предел выходных байтов или объектов PDF.</summary>
    OutputCapacity
}
