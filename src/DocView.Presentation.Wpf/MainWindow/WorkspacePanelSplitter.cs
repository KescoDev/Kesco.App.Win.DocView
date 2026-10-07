using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Resizes an explicit pair of workspace tracks even when an optional message track lies between them.</summary>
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

    /// <summary>Creates an owned splitter with explicit track identities and a completed-input notification.</summary>
    internal WorkspacePanelSplitter(Grid owner, bool columns, int first, int second, string id, Action committed)
    {
        this.owner = owner; this.columns = columns; this.first = first; this.second = second; this.committed = committed;
        HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
        Background = SystemColors.ControlBrush; Focusable = true; Cursor = columns ? Cursors.SizeWE : Cursors.SizeNS;
        AutomationProperties.SetAutomationId(this, id);
        AutomationProperties.SetName(this, columns ? "Изменить ширину панелей" : "Изменить высоту панелей");
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, SystemColors.ControlBrush);
        Template = new ControlTemplate(typeof(Thumb)) { VisualTree = border };
        DragStarted += (_, _) => { Begin(); dragOrigin = Mouse.GetPosition(owner); };
        DragDelta += (_, _) =>
        {
            var current = Mouse.GetPosition(owner);
            // Thumb-relative deltas depend on whether layout has already moved the thumb between input events.
            // The owning grid stays fixed, so its pointer displacement cannot accumulate overshoot or lose movement.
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

    /// <summary>Captures actual arranged geometry and both original ownership modes before one input gesture.</summary>
    private void Begin()
    {
        if (resizing || !IsEnabled) return;
        originalFirst = Length(first); originalSecond = Length(second);
        initialFirst = Actual(first); total = initialFirst + Actual(second); displacement = 0;
        minimum = Math.Max(Minimum(first), total - Maximum(second));
        maximum = Math.Min(Maximum(first), total - Minimum(second));
        if (first == 0 && second == 4 && columns)
        { minimum = Math.Max(minimum, total * .1); maximum = Math.Min(maximum, total * .75); }
        resizing = double.IsFinite(total) && total > 0 && minimum <= maximum;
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

    /// <summary>Applies bounded live geometry without replacing an absolute neighbor's size or a star's resize mode.</summary>
    private void Apply(double delta)
    {
        if (!resizing || !double.IsFinite(delta)) return;
        displacement = delta;
        double size = Math.Clamp(initialFirst + displacement, minimum, maximum);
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

    /// <summary>Restores cancelled geometry or reports one completed gesture; the owner controls capture/persistence.</summary>
    private void Finish(bool cancelled)
    {
        if (!resizing) return;
        resizing = false;
        if (cancelled) { Set(first, originalFirst); Set(second, originalSecond); }
        else if (displacement != 0) committed();
    }
}
