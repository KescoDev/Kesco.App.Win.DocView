using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Искусственная видимая строка журнала изображения для проверки поисковых контрактов без реальной почты, принтера и факса.</summary>
/// <remarks>Successful/Outgoing filter outgoing distribution searches, matching the combined log view.
/// IncomingFaxCriterion instead requires Fax and !Outgoing regardless of Successful (DIV-021).
/// Rows represent events already linked to authorized images; an unlinked fax has no row here.
/// Caller supplies visibility; the simulator does not reproduce production ACLs or database collation.</remarks>
public sealed record SimulatedDistributionEvent(int DocumentId, int ImageId, ImageDistributionChannel Channel,
    int? EmployeeId, DateTime? At, string Destination, bool Successful = true, bool Outgoing = true);

/// <summary>Аналог условий распространения в памяти, включая объединение сотрудников внутри одного изображения и канала.</summary>
internal sealed class SimulatedDistributionMatcher(ImageDistributionCriterion criterion)
{
    /// <summary>Проверяет видимый снимок документа; отсутствие подходящего события удовлетворяет отрицательному критерию.</summary>
    internal bool Matches(IReadOnlyList<SimulatedDistributionEvent> events)
    {
        bool positive = events.GroupBy(x => x.ImageId).Any(image =>
            new[] { ImageDistributionChannel.Email, ImageDistributionChannel.Download, ImageDistributionChannel.Print, ImageDistributionChannel.Fax }
            .Where(channel => criterion.Channels.HasFlag(channel)).Any(channel =>
            {
                var matching = image.Where(e => e.Channel == channel &&
                    (channel != ImageDistributionChannel.Fax || e.Successful && e.Outgoing) &&
                    (!criterion.From.HasValue || e.At >= criterion.From) && (!criterion.Until.HasValue || e.At < criterion.Until) &&
                    (criterion.Destination.Length == 0 || (criterion.ContainsText
                        ? e.Destination.Contains(criterion.Destination, StringComparison.OrdinalIgnoreCase)
                        : e.Destination.StartsWith(criterion.Destination, StringComparison.OrdinalIgnoreCase)))).ToArray();
                return criterion.Employees.Count == 0 ? matching.Length > 0 : criterion.EveryEmployee
                    ? criterion.Employees.All(id => matching.Any(e => e.EmployeeId == id))
                    : matching.Any(e => e.EmployeeId.HasValue && criterion.Employees.Contains(e.EmployeeId.Value));
            }));
        return criterion.Negated ? !positive : positive;
    }

}
