using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Плитки миниатюр постоянной высоты с повторным использованием; изменение размера меняет столбцы без создания невидимых контейнеров.</summary>
internal sealed class ThumbnailTilePanel : VirtualizingPanel, IScrollInfo
{
    internal const double TileHeight = ThumbnailVisuals.TileHeight;
    private const double MinimumWidth = ThumbnailVisuals.TileWidth;
    private double offset, extent, width, height;
    private int columns = 1;
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public double ExtentWidth => width;
    public double ExtentHeight => extent;
    public double ViewportWidth => width;
    public double ViewportHeight => height;
    public double HorizontalOffset => 0;
    public double VerticalOffset => offset;
    public ScrollViewer ScrollOwner { get; set; } = null!;

    protected override Size MeasureOverride(Size available)
    {
        var owner = ItemsControl.GetItemsOwner(this);
        if (owner is null) return new();
        width = double.IsFinite(available.Width) ? Math.Max(1, available.Width) : Math.Max(MinimumWidth, ActualWidth);
        height = double.IsFinite(available.Height) ? Math.Max(0, available.Height) : Math.Max(TileHeight, ActualHeight);
        // Ограничение покрывает все видимые плитки даже в высокой области просмотра.
        int rowsVisible = Math.Max(1, (int)Math.Ceiling(height / TileHeight) + 1);
        int nextColumns = Math.Max(1, Math.Min(Math.Min(8, 128 / rowsVisible), (int)Math.Floor(width / MinimumWidth)));
        if (!ImageResizeGesture.IsDeferred(this) && columns != nextColumns) { offset = Math.Floor(offset / TileHeight) * columns / nextColumns * TileHeight; columns = nextColumns; }
        extent = Math.Ceiling((double)owner.Items.Count / columns) * TileHeight;
        offset = Math.Clamp(offset, 0, Math.Max(0, extent - height));
        int first = Math.Min(owner.Items.Count, (int)Math.Floor(offset / TileHeight) * columns);
        int last = Math.Min(owner.Items.Count - 1, (int)Math.Ceiling((offset + height) / TileHeight) * columns - 1);
        // Доступ к потомкам инициализирует генератор узла размещения элементов при первом измерении.
        var children = InternalChildren;
        var generator = ItemContainerGenerator;
        for (int i = InternalChildren.Count - 1; i >= 0; i--)
        {
            int index = owner.ItemContainerGenerator.IndexFromContainer(InternalChildren[i]);
            if (index >= first && index <= last) continue;
            var position = new GeneratorPosition(i, 0);
            if (generator is IRecyclingItemContainerGenerator recycling) recycling.Recycle(position, 1);
            else generator.Remove(position, 1);
            RemoveInternalChildRange(i, 1);
        }
        if (first <= last)
        {
            var position = generator.GeneratorPositionFromIndex(first);
            int childIndex = position.Offset == 0 ? position.Index : position.Index + 1;
            using (generator.StartAt(position, GeneratorDirection.Forward, true))
                for (int index = first; index <= last; index++, childIndex++)
                {
                    var child = (UIElement)generator.GenerateNext(out bool created);
                    // Повторно используемые контейнеры могут возвращаться с created=false, будучи отсоединёнными от панели.
                    if (created || !children.Contains(child))
                    {
                        if (childIndex >= InternalChildren.Count) AddInternalChild(child); else InsertInternalChild(childIndex, child);
                        generator.PrepareItemContainer(child);
                    }
                    child.Measure(new(MinimumWidth, TileHeight));
                }
        }
        ScrollOwner?.InvalidateScrollInfo();
        return new(width, height);
    }
    protected override Size ArrangeOverride(Size final)
    {
        var owner = ItemsControl.GetItemsOwner(this);
        foreach (UIElement child in InternalChildren)
        {
            int index = owner.ItemContainerGenerator.IndexFromContainer(child);
            child.Arrange(new(index % columns * MinimumWidth, index / columns * TileHeight - offset, MinimumWidth, TileHeight));
        }
        return final;
    }
    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        base.OnItemsChanged(sender, args);
        if (args.Action is System.Collections.Specialized.NotifyCollectionChangedAction.Remove or
            System.Collections.Specialized.NotifyCollectionChangedAction.Replace or System.Collections.Specialized.NotifyCollectionChangedAction.Move)
            RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
        InvalidateMeasure();
    }
    protected override void BringIndexIntoView(int index)
    {
        double top = index / columns * TileHeight;
        if (top < offset) SetVerticalOffset(top);
        else if (top + TileHeight > offset + height) SetVerticalOffset(top + TileHeight - height);
    }
    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        var owner = ItemsControl.GetItemsOwner(this);
        if (ItemsControl.ContainerFromElement(owner, visual as DependencyObject) is { } container)
            BringIndexIntoView(owner.ItemContainerGenerator.IndexFromContainer(container));
        return rectangle;
    }
    public void SetVerticalOffset(double value)
    {
        if (double.IsNaN(value)) return;
        value = Math.Clamp(value, 0, Math.Max(0, extent - height));
        if (value == offset) return;
        offset = value; InvalidateMeasure(); ScrollOwner?.InvalidateScrollInfo();
    }
    public void SetHorizontalOffset(double value) { }
    public void LineUp() => SetVerticalOffset(offset - TileHeight);
    public void LineDown() => SetVerticalOffset(offset + TileHeight);
    public void PageUp() => SetVerticalOffset(offset - height);
    public void PageDown() => SetVerticalOffset(offset + height);
    public void MouseWheelUp() => SetVerticalOffset(offset - TileHeight * 3);
    public void MouseWheelDown() => SetVerticalOffset(offset + TileHeight * 3);
    public void LineLeft() { }
    public void LineRight() { }
    public void PageLeft() { }
    public void PageRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }
}
