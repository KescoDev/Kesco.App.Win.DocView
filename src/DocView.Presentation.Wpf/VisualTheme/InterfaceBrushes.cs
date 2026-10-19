using System.Windows;
using System.Windows.Media;
using DocView.Infrastructure;

namespace DocView.Presentation.Wpf;

/// <summary>Изменяемые кисти оформления во владении Dispatcher. Используются только явными вызовами интерфейса; пиксели документа не меняются.</summary>
/// <remarks>Each entry remembers its original color for exact Legacy restoration. Color changes repaint existing
/// controls/templates without replacing controls, bindings, selections, data or virtualization.</remarks>
internal static class InterfaceBrushes
{
    private static readonly Dictionary<(Color Original, string Role), Entry> brushes = [];
    private sealed class Entry : System.ComponentModel.INotifyPropertyChanged
    {
        public Color Color { get; private set; }
        internal SolidColorBrush Brush { get; } = new();
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        internal Entry(Color color)
        {
            Color = color;
            // Привязка предотвращает замораживание этой общей изменяемой кисти палитры при фиксации Style/Template.
            System.Windows.Data.BindingOperations.SetBinding(Brush, SolidColorBrush.ColorProperty,
                new System.Windows.Data.Binding(nameof(Color)) { Source = this, Mode = System.Windows.Data.BindingMode.OneWay });
        }
        internal void Set(Color value) { Color = value; PropertyChanged?.Invoke(this, new(nameof(Color))); }
    }
    internal static InterfaceVariant Variant { get; private set; }
    internal static SolidColorBrush For(Brush original, string role)
    {
        var color = ((SolidColorBrush)original).Color;
        var key = (color, role);
        if (!brushes.TryGetValue(key, out var value)) brushes.Add(key, value = new Entry(Resolve(color, role)));
        return value.Brush;
    }
    internal static void Apply(InterfaceVariant variant)
    {
        Variant = variant;
        foreach (var (key, value) in brushes) value.Set(Resolve(key.Original, key.Role));
    }
    private static Color Resolve(Color original, string role)
    {
        if (Variant == InterfaceVariant.Legacy || SystemParameters.HighContrast) return original;
        bool dark = Variant == InterfaceVariant.Dark;
        string value = role switch
        {
            "Surface" => dark ? "#25282E" : "#FFFFFF",
            "Canvas" => dark ? "#1C1F24" : "#F3F5F8",
            "Border" => dark ? "#454B56" : "#D5DBE4",
            "Secondary" => dark ? "#B8C0CD" : "#5C6777",
            "Accent" => dark ? "#85BBFA" : "#2463A8",
            "Selection" => dark ? "#435775" : "#D6E6FA",
            "Hover" => dark ? "#343F50" : "#E7EFFA",
            "Error" => dark ? "#FF9BAB" : "#AF2537",
            _ => dark ? "#EDF0F5" : "#252B36"
        };
        return (Color)ColorConverter.ConvertFromString(value);
    }
    internal static Brush Control => For(SystemColors.ControlBrush, "Canvas");
    internal static Brush Window => For(SystemColors.WindowBrush, "Surface");
    internal static Brush ControlDark => For(SystemColors.ControlDarkBrush, "Border");
    internal static Brush ControlLight => For(SystemColors.ControlLightBrush, "Surface");
    internal static Brush ControlLightLight => For(SystemColors.ControlLightLightBrush, "Surface");
    internal static Brush ActiveBorder => For(SystemColors.ActiveBorderBrush, "Border");
    internal static Brush ControlText => For(SystemColors.ControlTextBrush, "Text");
    internal static Brush WindowText => For(SystemColors.WindowTextBrush, "Text");
    internal static Brush Highlight => For(SystemColors.HighlightBrush, "Selection");
    internal static Brush HighlightText => For(SystemColors.HighlightTextBrush, "Text");
    internal static Brush GrayText => For(SystemColors.GrayTextBrush, "Secondary");
    internal static Brush AliceBlue => For(Brushes.AliceBlue, "Canvas");
    internal static Brush WhiteSmoke => For(Brushes.WhiteSmoke, "Canvas");
    internal static Brush LightGray => For(Brushes.LightGray, "Border");
    internal static Brush DarkRed => For(Brushes.DarkRed, "Error");
    internal static Brush Firebrick => For(Brushes.Firebrick, "Error");
    internal static Brush DimGray => For(Brushes.DimGray, "Secondary");
    internal static Brush CornflowerBlue => For(Brushes.CornflowerBlue, "Accent");
    internal static Brush Blue => For(Brushes.Blue, "Accent");
}
