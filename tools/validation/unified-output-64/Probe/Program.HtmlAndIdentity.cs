using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit.Text;

internal static partial class Program
{
    private static async Task RunHtmlAndIdentityAsync()
    {
        var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null,
            new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255 }, 8);
        using var encoded = new MemoryStream(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); encoder.Save(encoded);
        ImmutableArray<MailInlineResource> resources = [new("fixture.image", "image/png", [.. encoded.ToArray()])];
        const string original = "<html><body><table><tr><td>A&nbsp;&nbsp;B</td><td>C</td></tr><tr><td>D</td><td>E</td></tr></table>" +
            "<ol><li>one<ul><li>nested</li></ul></li><li>two</li></ol><p><a href=\"https://example.invalid/path?a=1&amp;b=2\">link</a>" +
            "<span style=\"color:#123456;font-size:18px;font-family:Arial\"><b>bold<i>italic</i></b></span>" +
            "<img src=\"cid:fixture.image\" alt=\"authored fixture\" width=\"20\" height=\"20\"></p></body></html>";
        foreach (bool edit in new[] { false, true })
        {
            var transport = new CaptureTransport(Path.Combine(root, edit ? "html-edit" : "html-no-edit"));
            await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
            await using var mail = new MailComposeViewModel(new MailWorkflow(delivery, new HtmlPreparation(), transport), 7,
                [new("sender@example.invalid", "Sender")], [new("recipient@example.invalid", "Recipient")], new(OutputTransport.Email, "", []))
            { Subject = "Authored rich HTML fixture", HtmlBody = original, InlineResources = resources, ConfirmedWithoutAttachments = true };
            var type = Wpf.GetType("DocView.Presentation.Wpf.MailRichTextEditor", true)!;
            int changes = 0;
            var editor = (FrameworkElement)Activator.CreateInstance(type, Instance, null,
                [original, (Action<string>)(value => { mail.HtmlBody = value; changes++; }), resources], null)!;
            var window = new Window { Content = editor, Width = 700, Height = 600, Title = "Authored HTML preservation proof" };
            window.Show(); await Settle(window);
            var input = Visuals(editor).OfType<RichTextBox>().Single();
            Check(input.IsVisible && !input.IsReadOnly, "Html:SupportedFixtureEditable");
            var table = input.Document.Blocks.OfType<Table>().Single();
            Check(table.RowGroups.Single().Rows.Count == 2 && table.RowGroups.Single().Rows.All(x => x.Cells.Count == 2), "Html:FourSeparateVisibleCells");
            Check(changes == 0 && mail.HtmlBody == original, "Html:ImportDoesNotReplaceOriginal");
            if (edit)
            {
                var run = ((Paragraph)table.RowGroups.Single().Rows.First().Cells.First().Blocks.First()).Inlines.OfType<Run>().Single();
                run.Text = "X" + run.Text; await Settle(window);
                Check(changes > 0, "Html:SingleCharacterEditCaptured");
                Check(!mail.HtmlBody.Contains("<p><p>"), "Html:NoNestedParagraphMarkup");
                Check(mail.HtmlBody.Contains("&#160;&#160;") || mail.HtmlBody.Contains("&nbsp;&nbsp;") || mail.HtmlBody.Contains("\u00a0\u00a0"), "Html:NonbreakingSpacesRetained");
            }
            Capture(window, edit ? "html-edited.png" : "html-unedited.png");
            await mail.SendAsync();
            Check(mail.Receipt?.State == DeliveryState.Accepted && transport.Drafts.Count == 1, "Html:ActualFakeTransportReceivedOneDraft");
            var sent = transport.Drafts.Single();
            Check(sent.HtmlBody == mail.HtmlBody && CountTag(sent.HtmlBody, "td") == 4 && CountTag(sent.HtmlBody, "li") == 3 &&
                CountTag(sent.HtmlBody, "ol") == 1 && CountTag(sent.HtmlBody, "ul") == 1 && CountTag(sent.HtmlBody, "a") == 1 && CountTag(sent.HtmlBody, "img") == 1,
                "Html:CapturedCellsListsLinkAndInlineImagePreserved");
            Check(sent.InlineResources.Single().ContentId == "fixture.image" && sent.InlineResources.Single().Bytes.SequenceEqual(resources.Single().Bytes), "Html:CapturedCidHasExactResourceBytes");
            Check(!edit ? sent.HtmlBody == original : sent.HtmlBody.Contains("XA"), "Html:CapturedBodyReflectsExactEditChoice");
            window.Close();
        }
        foreach (string unsupported in new[] { "<p>original<video src='private'></video></p>",
            "<img src='https://example.invalid/no-download.png'>", "<img src='cid:missing'>",
            "<table><tbody style='display:none'><tr><td>hidden</td></tr></tbody></table>",
            "<img src='cid:fixture.image' style='display:none'>", "<p>A<br style='display:none'>B</p>",
            "<p style='color:#FF000000'>CSS RGBA is not WPF ARGB</p>" })
        {
            string? replacement = null; var type = Wpf.GetType("DocView.Presentation.Wpf.MailRichTextEditor", true)!;
            var view = (FrameworkElement)Activator.CreateInstance(type, Instance, null, [unsupported, (Action<string>)(x => replacement = x), MailInlineResource.Capture(unsupported, resources)], null)!;
            Check(Visuals(view).OfType<TextBlock>().Any(x => System.Windows.Automation.AutomationProperties.GetAutomationId(x) == "Mail.Body.Unsupported"), "Html:UnsupportedExplainedBeforeEditing");
            Visuals(view).OfType<RichTextBox>().Single().AppendText("X"); Check(replacement is null, "Html:UnsupportedOriginalNeverOverwritten");
        }
        Check(MailInlineResource.Capture("<p>image removed</p>", resources).IsEmpty, "Html:DeletedInlineResourceExcludedFromCapture");
        Check(!MailInlineResource.Validate("<img src='cid:missing'>", resources), "Html:UnresolvedCidCannotSend");
        const string nested = "<table><tr><td>A<table><tr><td>B</td></tr></table>C</td></tr></table>";
        var htmlType = Wpf.GetType("DocView.Presentation.Wpf.MailRichTextEditor", true)!; string? nestedEdited = null;
        var nestedView = (FrameworkElement)Activator.CreateInstance(htmlType, Instance, null, [nested, (Action<string>)(x => nestedEdited = x)], null)!;
        var nestedInput = Visuals(nestedView).OfType<RichTextBox>().Single();
        Check(!nestedInput.IsReadOnly && nestedInput.Document.Blocks.OfType<Table>().Single().RowGroups.Single().Rows.Single().Cells.Single().Blocks.OfType<Table>().Count() == 1,
            "Html:NestedTableRemainsInsideOriginalCell");
        nestedInput.AppendText("X");
        Check(nestedEdited is not null && CountTag(nestedEdited, "table") == 2 && CountTag(nestedEdited, "td") == 2, "Html:NestedTableStructureSurvivesOrdinaryEdit");
        const string grouped = "<table><thead><tr><th>header</th></tr></thead><tbody style='color:#123456'><tr><td>body</td></tr></tbody></table>";
        string? groupEdited = null;
        var groupView = (FrameworkElement)Activator.CreateInstance(htmlType, Instance, null, [grouped, (Action<string>)(x => groupEdited = x)], null)!;
        var groupInput = Visuals(groupView).OfType<RichTextBox>().Single(); groupInput.AppendText("X");
        Check(groupEdited is not null && CountTag(groupEdited, "thead") == 1 && CountTag(groupEdited, "tbody") == 1 && CountTag(groupEdited, "th") == 1,
            "Html:TableSectionAndHeaderSemanticsSurviveEdit");
        string? styledEdited = null;
        var styledView = (FrameworkElement)Activator.CreateInstance(htmlType, Instance, null,
            ["<p style='color:transparent;font-weight:600;font-style:oblique'>body</p><font color='red' style='color:#123456'>precedence</font>", (Action<string>)(x => styledEdited = x)], null)!;
        Visuals(styledView).OfType<RichTextBox>().Single().AppendText("X");
        Check(styledEdited is not null && styledEdited.Contains("color:transparent") && styledEdited.Contains("font-weight:600") && styledEdited.Contains("font-style:oblique") && styledEdited.Contains("color:#123456"),
            "Html:TransparentNumericWeightObliqueAndCssPrecedencePreserved");
        var archiveA = OutputDocumentIdentity.From(new ArchiveOutputSource(10, 100));
        Check(archiveA == OutputDocumentIdentity.From(new ArchiveOutputSource(10, 101)) && archiveA != OutputDocumentIdentity.From(new ArchiveOutputSource(20, 200)), "Identity:ArchiveDocumentGroupsIgnoreImageAndCaption");
        var localA = OutputDocumentIdentity.From(new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FreeFile));
        Check(localA != OutputDocumentIdentity.From(new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FreeFile)) && localA != archiveA, "Identity:LocalRegistrationsRemainDistinct");
    }
    private static int CountTag(string html, string name)
    {
        using var reader = new StringReader(html); var tokenizer = new HtmlTokenizer(reader); int count = 0;
        while (tokenizer.ReadNextToken(out var token)) if (token is HtmlTagToken { IsEndTag: false } tag && tag.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) count++;
        return count;
    }
    private sealed class HtmlPreparation : IMailPreparation
    {
        public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token) => ValueTask.FromResult(OutputFactsReadResult.Completed([]));
        public ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token) => ValueTask.FromResult<IPreparedMail>(new HtmlPrepared(request));
    }
    private sealed class HtmlPrepared(MailPreparationRequest request) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ImmutableArray<MailAttachmentRead> Attachments => [];
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
}
