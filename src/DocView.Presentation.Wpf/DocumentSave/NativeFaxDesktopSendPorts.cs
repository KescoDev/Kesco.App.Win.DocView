using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Явные зафиксированные интерфейсы реальной отправки факса; сборка зависимостей предоставляет фактические полномочия источника, аудита и телефонии.</summary>
/// <remarks>No default native producer or simulator fallback. All ports are borrowed for desktop lifetime;
/// the existing desktop DeliveryCoordinator exclusively owns each returned prepared source until dispatch drains.
/// Directory authority remains a separate DS_person FaxRecipientService. Supplying these ports does not authorize
/// external dialing or imply an original server job correlation contract.</remarks>
public sealed record NativeFaxDesktopSendPorts(IFaxOperatorRights Rights, IFaxSendPreparation Preparation, IFaxSender Sender)
{
    /// <summary>Отсутствие реальных полномочий, подготовки и отправителя запрещает отправку независимо от архивного Save и почты.</summary>
    public bool IsConfigured => Rights is not null && Preparation is not null && Sender is not null;
    /// <summary>Не раскрывает настройки реализации через стандартное форматирование.</summary>
    public override string ToString() => nameof(NativeFaxDesktopSendPorts);
}
