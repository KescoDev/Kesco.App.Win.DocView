using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Local image entry into the same output copy editor and Disk release form.</summary>
internal sealed class LocalImageOutputWindow(ImageOutputViewModel model, ILoggerFactory logging) : ImageOutputWindow(model, logging);
