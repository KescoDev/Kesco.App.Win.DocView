using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class CatalogViewModel
{
    /// <summary>Только будущие всплывающие окна связей фиксируют это значение по умолчанию; существующее окно владеет независимыми настройками.</summary>
    public DocumentLinkViewPreferences LinkDisplayPreferences { get; private set; } = new();
    /// <summary>Принимает локальные значения отображения по умолчанию без навигации, чтения, записи и отмены.</summary>
    public void ConfigureLinkDisplayPreferences(DocumentLinkDisplayPreference preferences)
    {
        if (closed) return;
        preferences.Validate();
        LinkDisplayPreferences = new(preferences.TypeGroupingThreshold, preferences.Sort);
    }
}
