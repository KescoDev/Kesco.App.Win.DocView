using System.Collections;

namespace DocView.Presentation.Core;

/// <summary>Неизменяемые индексированные варианты страниц от единицы для виртуализируемого выбора WPF/Avalonia без выделения массива размером с документ.</summary>
/// <remarks>Preview adapters create this metadata-only view when the current page count changes.
/// Indexed access boxes only the requested number; enumeration is lazy and never reads pixels or starts decoding.
/// It owns no external resources and can be borrowed by one or more collection views.</remarks>
public sealed class PreviewPageNumbers : IList
{
    /// <summary>Создаёт варианты страниц для неотрицательного числа страниц разрешённого изображения; ноль означает отсутствие текущего содержимого.</summary>
    public PreviewPageNumbers(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count); Count = count;
    }

    /// <inheritdoc />
    public int Count { get; }
    /// <inheritdoc />
    public bool IsReadOnly => true;
    /// <inheritdoc />
    public bool IsFixedSize => true;
    /// <inheritdoc />
    public bool IsSynchronized => false;
    /// <inheritdoc />
    public object SyncRoot => this;
    /// <inheritdoc />
    public object? this[int index]
    {
        get { ArgumentOutOfRangeException.ThrowIfNegative(index); if (index >= Count) throw new ArgumentOutOfRangeException(nameof(index)); return index + 1; }
        set => throw new NotSupportedException();
    }
    /// <inheritdoc />
    public bool Contains(object? value) => IndexOf(value) >= 0;
    /// <inheritdoc />
    public int IndexOf(object? value) => value is int page && page > 0 && page <= Count ? page - 1 : -1;
    /// <inheritdoc />
    public IEnumerator GetEnumerator() { for (int index = 0; index < Count; index++) yield return index + 1; }
    /// <inheritdoc />
    public void CopyTo(Array array, int index)
    {
        ArgumentNullException.ThrowIfNull(array); ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (array.Rank != 1 || array.GetLowerBound(0) != 0 || index > array.Length || Count > array.Length - index)
            throw new ArgumentException("Insufficient one-dimensional destination.", nameof(array));
        for (int page = 0; page < Count; page++) array.SetValue(page + 1, index + page);
    }
    /// <inheritdoc />
    public int Add(object? value) => throw new NotSupportedException();
    /// <inheritdoc />
    public void Clear() => throw new NotSupportedException();
    /// <inheritdoc />
    public void Insert(int index, object? value) => throw new NotSupportedException();
    /// <inheritdoc />
    public void Remove(object? value) => throw new NotSupportedException();
    /// <inheritdoc />
    public void RemoveAt(int index) => throw new NotSupportedException();
}
