using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Email entry into the common image editing and release form.</summary>
public sealed class MailComposeWindow : ImageOutputWindow
{
    /// <summary>Preserves passive existing caller compatibility, including paused fax composition.</summary>
    public MailComposeWindow(MailComposeViewModel model, Func<ValueTask>? release = null)
        : this(new(OutputTransport.Email, null, NullLoggerFactory.Instance, model, release: release), NullLoggerFactory.Instance) { }
    /// <summary>Uses the same output-copy state and editor body as Disk.</summary>
    public MailComposeWindow(ImageOutputViewModel model, ILoggerFactory logging) : base(model, logging) { }
}
