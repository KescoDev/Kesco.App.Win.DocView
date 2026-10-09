using DocView.Application;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Single desktop logging composition: standard .NET classification/redaction before the common provider.</summary>
/// <remarks>Called by Program before WPF and by contract tests. Does not activate telemetry network exporters,
/// sampling, extra buffering, timers or raw exception enrichment. Confidential/personal/unknown classifications
/// use the standard erasing redactor, then the provider's closed safe-field contracts protect ordinary legacy
/// ILogger calls and scopes. File/console/mail therefore share the same redacted producer snapshot.</remarks>
public static class DocViewLoggingComposition
{
    /// <summary>Creates the owned standard factory; caller also awaits the sink's bounded off-UI drain.</summary>
    public static ILoggerFactory CreateFactory(JsonFileLoggerProvider sink) => LoggerFactory.Create(builder =>
    {
        if (sink.DisableAnonymization)
            builder.Services.AddSingleton<IRedactorProvider>(NullRedactorProvider.Instance);
        else
        {
            builder.Services.AddRedaction(redaction =>
            {
                redaction.SetRedactor<ErasingRedactor>(DocViewLogClassifications.Confidential, DocViewLogClassifications.Personal);
                redaction.SetFallbackRedactor<ErasingRedactor>();
            });
        }
        // Generated classified events require an explicit pass-through provider in readable mode;
        // simply omitting EnableRedaction silently erases their values in the generated fallback.
        builder.EnableRedaction(redaction => redaction.ApplyDiscriminator = false);
        builder.SetMinimumLevel(LogLevel.Trace).AddProvider(sink);
    });
}
