using System.Globalization;

namespace DocView.Application;

/// <summary>Original UsersURL + employee ID, resolved through the existing documents URLs reader.</summary>
public sealed class EmployeeProfileNavigation(IWebFormAddressReader reader)
{
    public async Task<Uri> ResolveAsync(int employeeId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var prefix = await reader.ReadAsync(WebFormAddressKind.EmployeeProfile, deadline.Token);
        token.ThrowIfCancellationRequested();
        if (prefix is null) throw new DocumentContentException("Адрес карточки сотрудника не настроен.");
        string address = prefix.AbsoluteUri + employeeId.ToString(CultureInfo.InvariantCulture);
        if (address.Length > 4096 || !Uri.TryCreate(address, UriKind.Absolute, out var result) || result.Scheme is not ("http" or "https") ||
            result.UserInfo.Length != 0 || result.Fragment.Length != 0) throw new DocumentContentException("Некорректный адрес карточки сотрудника.");
        return result;
    }
}
