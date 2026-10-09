using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;

/// <summary>Read-only audit observations of the actual parser and fax view; never dispatches SQL, delivery or save.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1) return 2;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
        var legacyCommand = "<opendoc id='101' imageid='-2' page='1'/>";
        var parsed = StartupCommandLine.Parse([legacyCommand]);
        bool faxParsed = LegacyNotificationParser.TryParse(Encoding.ASCII.GetBytes("12|7"), out var faxHint);
        var auditTimestamp = new DateTime(2026, 10, 9, 7, 0, 0, DateTimeKind.Unspecified);
        // Constructor inspection only: no Show/Loaded, no provider operation, no external endpoint.
        var fixture = new SimulatedFaxWorkspace(1, [], new());
        var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var model = new FaxViewModel(new(fixture, fixture, delivery), new(1, 7, FaxDirection.Incoming, false),
            save: (_, _) => throw new InvalidOperationException("Audit must never invoke Save"),
            composeMail: (_, _) => throw new InvalidOperationException("Audit must never compose mail"));
        var view = new FaxWindow(model);
        var elements = Walk(view.Content as DependencyObject).OfType<FrameworkElement>().ToArray();
        var grid = elements.OfType<DataGrid>().Single();
        var save = elements.OfType<Button>().Single(x => AutomationProperties.GetAutomationId(x) == "B18.Save");
        var mail = elements.OfType<Button>().Single(x => AutomationProperties.GetAutomationId(x) == "B18.Mail");
        var columns = grid.Columns.OfType<DataGridTextColumn>().Select(x => new
        {
            Property = (x.Binding as Binding)?.Path.Path,
            HasConverter = (x.Binding as Binding)?.Converter is not null,
            Format = (x.Binding as Binding)?.StringFormat
        }).ToArray();
        var modelDrain = model.DisposeAsync();
        var deliveryDrain = delivery.DisposeAsync();
        var result = new
        {
            Scope = "ACTUAL_TYPES_SYNTHETIC_CONSTRUCTOR_ONLY_NO_NATIVE_GUI_NO_SQL_NO_SEND",
            AuditedSource = "0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40",
            ExecutedAssemblySha256 = Hash(typeof(FaxWindow).Assembly.Location),
            ParserAssemblySha256 = Hash(typeof(StartupCommandLine).Assembly.Location),
            LegacyXmlUnchangedInRemainingArguments = parsed.RemainingArguments.SequenceEqual([legacyCommand]),
            FaxPacketParsed = faxParsed && faxHint?.Kind == DatabaseNotificationKind.Fax && faxHint.FolderId == 7,
            NoSelectedFax = model.Selected is null,
            SaveEnabledWithoutSelection = save.IsEnabled,
            MailEnabledWithoutSelection = mail.IsEnabled,
            Columns = columns,
            AuditDateUsesExplicitBusinessFormat = DocumentPropertyAuditDisplay.Format(auditTimestamp, TimeZoneInfo.Utc) == "09.10.2026 07:00:00",
            SyntheticSqlMutations = fixture.Mutations,
            WindowShown = view.IsVisible,
            ModelDrained = modelDrain.IsCompletedSuccessfully,
            DeliveryDrained = deliveryDrain.IsCompletedSuccessfully
        };
        File.WriteAllText(args[0], JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        // Constructor created no queued work; bounded wrapper also checks this process and its descendants.
        return result.LegacyXmlUnchangedInRemainingArguments && result.FaxPacketParsed &&
            result.AuditDateUsesExplicitBusinessFormat && fixture.Mutations == 0 && !view.IsVisible &&
            result.ModelDrained && result.DeliveryDrained ? 0 : 1;
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject? root)
    {
        if (root is null) yield break;
        yield return root;
        // A disconnected constructor tree has not applied templates; inspect explicit panel/content children.
        if (root is Panel panel)
            foreach (var child in panel.Children.OfType<DependencyObject>())
                foreach (var nested in Walk(child)) yield return nested;
        else if (root is ContentControl content && content.Content is DependencyObject child)
            foreach (var nested in Walk(child)) yield return nested;
        else if (root is Visual)
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
                foreach (var nested in Walk(VisualTreeHelper.GetChild(root, index))) yield return nested;
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
