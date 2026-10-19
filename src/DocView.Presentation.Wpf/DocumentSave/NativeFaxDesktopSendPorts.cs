using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit captured native fax-send ports; composition must supply actual source/audit/telephony authority.</summary>
/// <remarks>No default native producer or simulator fallback. All ports are borrowed for desktop lifetime;
/// the existing desktop DeliveryCoordinator exclusively owns each returned prepared source until dispatch drains.
/// Directory authority remains a separate DS_person FaxRecipientService. Supplying these ports does not authorize
/// external dialing or imply an original server job correlation contract.</remarks>
public sealed record NativeFaxDesktopSendPorts(IFaxOperatorRights Rights, IFaxSendPreparation Preparation, IFaxSender Sender)
{
    /// <summary>Missing native authority/preparation/sender refuses send independently of archive Save and mail.</summary>
    public bool IsConfigured => Rights is not null && Preparation is not null && Sender is not null;
    /// <summary>Does not expose implementation settings through default formatting.</summary>
    public override string ToString() => nameof(NativeFaxDesktopSendPorts);
}
