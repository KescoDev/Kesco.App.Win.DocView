using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Меняет размеры явной пары областей рабочей области, даже если между ними находится необязательная область сообщений.</summary>
/// <remarks>MainWindow owns this passive visual adapter. Standard PreviousAndNext resizing cannot identify
/// the document/list in the source-derived five-track grids when messages are hidden. Pointer and keyboard
/// input change only the designated pair; hidden tracks and persisted preferences are never read or written here.
/// Star tracks retain proportional resizing, fixed tracks retain pixels. Cancel restores the exact initial lengths.
/// The owner observes a committed change after WPF has arranged its tracks, then enqueues local preferences.</remarks>
internal sealed class WorkspacePanelSplitter : Thumb
{
    private readonly Grid owner;
    private readonly bool columns;
    private readonly int first, second;
    private readonly Action committed;
    private GridLength originalFirst, originalSecond;
    private double initialFirst, total, displacement, minimum, maximum;
    private Point dragOrigin;
    private bool resizing;
    private Transform? originalTransform;
    private TranslateTransform? preview;
    private readonly ILogger? logger;
    private readonly string action;
    private Guid operation;

    /// <summary>Создаёт собственный разделитель с явными идентификаторами областей и уведомлением завершённого ввода.</summary>
    internal WorkspacePanelSplitter(Grid owner, bool columns, int first, int second, string id, Action committed, ILogger? logger = null)
    {
        this.owner = owner; this.columns = columns; this.first = first; this.second = second; this.committed = committed;
        this.logger = logger; action = id;
        HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
        Background = InterfaceBrushes.Control; Focusable = true; Cursor = columns ? Cursors.SizeWE : Cursors.SizeNS;
        AutomationProperties.SetAutomationId(this, id);
        AutomationProperties.SetName(this, columns ? "Изменить ширину панелей" : "Изменить высоту панелей");
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Background)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        Template = new ControlTemplate(typeof(Thumb)) { VisualTree = border };
        DragStarted += (_, _) => { Begin(previewOnly: true); dragOrigin = Mouse.GetPosition(owner); };
        DragDelta += (_, _) =>
        {
            var current = Mouse.GetPosition(owner);
            // Смещения относительно Thumb зависят от того, успела ли компоновка переместить ползунок между событиями ввода.
            // Сетка владельца неподвижна, поэтому перемещение указателя относительно неё не накапливает перелёт и не теряет движение.
            Apply(columns ? current.X - dragOrigin.X : current.Y - dragOrigin.Y);
        };
        DragCompleted += (_, args) => Finish(args.Canceled);
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape && resizing) { CancelDrag(); args.Handled = true; return; }
            int direction = args.Key switch
            {
                Key.Left when columns => -1,
                Key.Right when columns => 1,
                Key.Up when !columns => -1,
                Key.Down when !columns => 1,
                _ => 0
            };
            if (direction == 0 || resizing) return;
            Begin(); Apply(direction * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1 : 10));
            Finish(false); args.Handled = true;
        };
        Unloaded += (_, _) => { if (resizing) { if (IsDragging) CancelDrag(); else Finish(true); } };
    }

    /// <summary>Фиксирует фактическую геометрию после компоновки и оба исходных режима владения до жеста ввода.</summary>
    private void Begin(bool previewOnly = false)
    {
        if (resizing || !IsEnabled) return;
        originalFirst = Length(first); originalSecond = Length(second);
        initialFirst = Actual(first); total = initialFirst + Actual(second); displacement = 0;
        minimum = Math.Max(Minimum(first), total - Maximum(second));
        maximum = Math.Min(Maximum(first), total - Minimum(second));
        if (first == 0 && second == 4 && columns)
        { minimum = Math.Max(minimum, total * .1); maximum = Math.Min(maximum, total * .75); }
        resizing = double.IsFinite(total) && total > 0 && minimum <= maximum;
        if (resizing && previewOnly)
        {
            ImageResizeGesture.Begin(owner); operation = ImageResizeGesture.Operation(owner); Log("Begin");
            originalTransform = RenderTransform;
            preview = new TranslateTransform();
            var transform = new TransformGroup();
            transform.Children.Add(originalTransform); transform.Children.Add(preview);
            RenderTransform = transform;
        }
    }

    private GridLength Length(int track) => columns ? owner.ColumnDefinitions[track].Width : owner.RowDefinitions[track].Height;
    private double Actual(int track) => columns ? owner.ColumnDefinitions[track].ActualWidth : owner.RowDefinitions[track].ActualHeight;
    private double Minimum(int track) => columns ? owner.ColumnDefinitions[track].MinWidth : owner.RowDefinitions[track].MinHeight;
    private double Maximum(int track) => columns ? owner.ColumnDefinitions[track].MaxWidth : owner.RowDefinitions[track].MaxHeight;
    private void Set(int track, GridLength value)
    {
        if (columns) owner.ColumnDefinitions[track].Width = value;
        else owner.RowDefinitions[track].Height = value;
    }

    /// <summary>Во время захвата мыши обновляет только ограниченный просмотр; клавиатура немедленно применяет один шаг.</summary>
    private void Apply(double delta)
    {
        if (!resizing || !double.IsFinite(delta)) return;
        displacement = delta;
        double size = Math.Clamp(initialFirst + displacement, minimum, maximum);
        if (preview is not null)
        {
            if (columns) preview.X = size - initialFirst; else preview.Y = size - initialFirst;
            return;
        }
        ApplyGeometry(size);
    }

    private void ApplyGeometry(double size)
    {
        if (originalFirst.IsStar && originalSecond.IsStar)
        {
            Set(first, new(Math.Max(.001, size), GridUnitType.Star));
            Set(second, new(Math.Max(.001, total - size), GridUnitType.Star));
        }
        else
        {
            Set(first, originalFirst.IsStar ? originalFirst : new(size));
            Set(second, originalSecond.IsStar ? originalSecond : new(total - size));
        }
    }

    /// <summary>Восстанавливает отменённую геометрию либо сообщает завершённый жест; владелец управляет фиксацией и хранением.</summary>
    private void Finish(bool cancelled)
    {
        if (!resizing) return;
        resizing = false;
        bool hadPreview = preview is not null;
        if (hadPreview && (Length(first) != originalFirst || Length(second) != originalSecond)) cancelled = true;
        if (hadPreview) { RenderTransform = originalTransform!; preview = null; originalTransform = null; }
        bool applied = false;
        try
        {
            if (cancelled) { if (!hadPreview) { Set(first, originalFirst); Set(second, originalSecond); } }
            else if (displacement != 0)
            {
                if (hadPreview) ApplyGeometry(Math.Clamp(initialFirst + displacement, minimum, maximum));
                applied = true; committed();
            }
        }
        finally
        {
            if (hadPreview) { ImageResizeGesture.End(owner); Log(cancelled || !applied && displacement != 0 ? "Cancel" : applied ? "Commit" : "Unchanged"); }
        }
    }
    private void Log(string outcome)
    { try { logger?.LogDebug("Workspace resize {Outcome}: {OperationId}, action {Action}", outcome, operation, action); } catch { } }
}
