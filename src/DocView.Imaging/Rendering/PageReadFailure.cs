using DocView.Imaging.Contracts;

namespace DocView.Imaging;

internal static class PageReadFailure
{
    internal static InvalidDataException Invalid(string stage, string reason, long? expected = null, long? actual = null)
    {
        var error = new InvalidDataException("Page read: " + reason);
        error.Data[PageFailureDiagnostic.ExceptionDataKey] = new PageFailureDiagnostic(stage, reason, Expected: expected, Actual: actual);
        return error;
    }
}
