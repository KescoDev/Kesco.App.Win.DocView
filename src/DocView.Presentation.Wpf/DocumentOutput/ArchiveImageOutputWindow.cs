using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Archive Disk entry into the common image editing and release form.</summary>
internal sealed class ArchiveImageOutputWindow(ImageOutputViewModel model, ILoggerFactory logging) : ImageOutputWindow(model, logging);
