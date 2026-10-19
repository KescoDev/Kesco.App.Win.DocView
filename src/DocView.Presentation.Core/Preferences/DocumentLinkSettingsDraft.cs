using System.ComponentModel;
using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Отдельный локальный черновик связей; исходные значения, изменения и отмена никогда не пишут в хранилище.</summary>
public sealed class DocumentLinkSettingsDraft : INotifyPropertyChanged
{
    private readonly CultureInfo culture;
    private int sort, mode;
    private string threshold;
    /// <summary>Однократно фиксирует региональные правила чисел, чтобы последующая смена языка интерфейса не переосмыслила ожидающий ввод.</summary>
    public DocumentLinkSettingsDraft(DocumentLinkDisplayPreference value, CultureInfo culture)
    {
        value.Validate(); this.culture = CultureInfo.ReadOnly((CultureInfo)culture.Clone());
        sort = value.Sort; mode = value.Mode; threshold = value.TypeGroupingThreshold.ToString(this.culture);
    }
    /// <summary>Импортированный порядок типов источника сохраняется без вымышленного действия текущей сортировки.</summary>
    public int Mode => mode;
    /// <summary>Исходный индекс сортировки документов 0/1/2, независимый от локализованных подписей.</summary>
    public int Sort { get => sort; set { if (sort == value) return; sort = value; Changed(); } }
    /// <summary>Неотрицательное число, разбираемое только по зафиксированным региональным правилам ввода.</summary>
    public string Threshold { get => threshold; set { if (threshold == value) return; threshold = value; Changed(); } }
    /// <summary>Сбрасывает только этот черновик к исходным значениям.</summary>
    public void Defaults() { sort = 2; mode = 1; threshold = 15.ToString(culture); Changed(); }
    /// <summary>Создаёт только проверенный снимок; вызывающий код явно применяет его к существующему владельцу профиля.</summary>
    public bool TryBuild(out DocumentLinkDisplayPreference? value)
    {
        value = null;
        if (sort is < 0 or > 2 || threshold is null || threshold.Length > 12 ||
            !int.TryParse(threshold, NumberStyles.Integer, culture, out int count) || count < 0) return false;
        value = new(mode, sort, count); return true;
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}
