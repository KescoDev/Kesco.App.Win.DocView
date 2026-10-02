using System.Runtime.CompilerServices;

// Allows deterministic sink/transport tests without exposing testing hooks in the desktop configuration.
[assembly: InternalsVisibleTo("DocView.Tests")]
