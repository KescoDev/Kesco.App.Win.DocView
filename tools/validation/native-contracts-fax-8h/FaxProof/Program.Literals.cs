using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    // Expected values are pinned literals; querying the catalog again would hide a missing import.
    private static void CheckChooserLiterals(FaxRecipientWindow window, string language, string title, string search,
        string previous, string next, string confirm, string cancel, string person, string number, string note, string initialStatus)
    {
        Check(window.Title == title, language + "TitleLiteral");
        Check(Find<Button>(window, "B18.Recipient.Search").Content?.ToString() == search, language + "SearchLiteral");
        Check(AutomationProperties.GetName(Find<TextBox>(window, "B18.Recipient.Prefix")) == search, language + "InputAccessibleNameLiteral");
        Check(Find<Button>(window, "B18.Recipient.Previous").Content?.ToString() == previous, language + "PreviousLiteral");
        Check(Find<Button>(window, "B18.Recipient.Next").Content?.ToString() == next, language + "NextLiteral");
        Check(Find<Button>(window, "B18.Recipient.Confirm").Content?.ToString() == confirm, language + "ConfirmLiteral");
        Check(Find<Button>(window, "B18.Recipient.Cancel").Content?.ToString() == cancel, language + "CancelLiteral");
        var columns = Find<DataGrid>(window, "B18.Recipient.Rows").Columns;
        Check(columns.Select(column => column.Header?.ToString()).SequenceEqual(new[] { person, number, note }), language + "ColumnHeadersLiteral");
        Check(Find<TextBlock>(window, "B18.Recipient.Status").Text == initialStatus, language + "InitialStatusLiteral");
    }
}
