using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Tests.DocumentOutput;

public sealed class OutputPlanTests
{
    [Theory]
    [InlineData("default", OutputPlanIssue.InvalidShape)]
    [InlineData("empty", OutputPlanIssue.EmptyOutput)]
    [InlineData("unchecked", OutputPlanIssue.EmptyOutput)]
    [InlineData("duplicate-slot", OutputPlanIssue.DuplicateIdentity)]
    [InlineData("duplicate-source", OutputPlanIssue.DuplicateIdentity)]
    [InlineData("unknown-transport", OutputPlanIssue.InvalidShape)]
    [InlineData("unknown-kind", OutputPlanIssue.InvalidShape)]
    [InlineData("null-item", OutputPlanIssue.InvalidShape)]
    [InlineData("default-artifacts", OutputPlanIssue.InvalidShape)]
    [InlineData("empty-version", OutputPlanIssue.InvalidShape)]
    [InlineData("empty-source", OutputPlanIssue.InvalidShape)]
    public void InvalidCompositionNeverProducesAPlan(string shape, OutputPlanIssue expected)
    {
        var item = OutputFixtures.Local(); var selection = OutputFixtures.Selection(item);
        selection = shape switch
        {
            "default" => selection with { Items = default },
            "empty" => selection with { Items = [] },
            "unchecked" => selection with { Items = [item with { IsSelected = false }] },
            "duplicate-slot" => selection with { Items = [item, item] },
            "duplicate-source" => selection with { Items = [item, item with { CapturedFacts = item.CapturedFacts with { ItemId = Guid.NewGuid() } }] },
            "unknown-transport" => selection with { Transport = (OutputTransport)55 },
            "unknown-kind" => selection with { Items = [item with { ContentKind = (OutputContentKind)55 }] },
            "null-item" => selection with { Items = [null!] },
            "empty-version" => selection with { Items = [item with { CapturedFacts = item.CapturedFacts with { ContentVersion = Guid.Empty } }] },
            "empty-source" => selection with { Items = [item with { CapturedFacts = item.CapturedFacts with { Source = new LocalOutputSource(Guid.Empty, OutputLocalProvenance.FreeFile) } }] },
            _ => selection with { Items = [item with { Artifacts = default }] }
        };
        var result = OutputPlanBuilder.Build(selection, []);
        Assert.Null(result.Plan); Assert.Equal(expected, result.Issue);
    }

    [Theory]
    [InlineData(OutputTransport.Download, true, false, false, OutputPlanStatus.Valid)]
    [InlineData(OutputTransport.Email, true, false, true, OutputPlanStatus.RightsDenied)]
    [InlineData(OutputTransport.Print, true, true, false, OutputPlanStatus.RightsDenied)]
    [InlineData(OutputTransport.Print, true, true, true, OutputPlanStatus.UnsupportedCapability)]
    public void TransportRightsAreIndependentAndPrintStillHasItsContractGate(OutputTransport transport,
        bool download, bool email, bool print, OutputPlanStatus expected)
    {
        var item = OutputFixtures.Paged();
        var result = OutputPlanBuilder.Build(OutputFixtures.Selection(item) with { Transport = transport },
            [item.CapturedFacts with { Rights = new(download, email, print) }]);
        Assert.Equal(expected, result.Status);
        if (transport == OutputTransport.Print && print) Assert.Equal(OutputPlanIssue.PrintContractRequired, result.Issue);
    }

    [Fact]
    public void MixedRightsRefuseTheWholeCaptureUntilAnExplicitSubsetIsChosen()
    {
        var a = OutputFixtures.Local(); var b = OutputFixtures.Local();
        var result = OutputPlanBuilder.Build(OutputFixtures.Selection(a, b), [a.CapturedFacts, b.CapturedFacts with { Rights = default }]);
        Assert.Equal(OutputPlanIssue.MixedRights, result.Issue); Assert.Null(result.Plan);
        Assert.Single(OutputFixtures.Plan(a).Items);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("revision")]
    [InlineData("source")]
    [InlineData("unavailable")]
    public void FreshFactsCannotRetargetAnImmutableCapture(string change)
    {
        var item = OutputFixtures.Local(); var facts = item.CapturedFacts;
        var current = change switch
        {
            "version" => facts with { ContentVersion = Guid.NewGuid() },
            "revision" => facts with { EditingRevision = 1 },
            "source" => facts with { Source = new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FreeFile) },
            _ => facts with { Available = false }
        };
        var result = OutputPlanBuilder.Build(OutputFixtures.Selection(item), [current]);
        Assert.Equal(OutputPlanIssue.SourceChanged, result.Issue); Assert.Null(result.Plan);
    }

    [Fact]
    public void MissingExtraAndMismatchedFactsNeverAuthorizeOutput()
    {
        var item = OutputFixtures.Local(); var selection = OutputFixtures.Selection(item);
        foreach (var rows in new ImmutableArray<OutputItemFacts>[] { default, [], [item.CapturedFacts, OutputFixtures.Local().CapturedFacts], [OutputFixtures.Local().CapturedFacts] })
            Assert.Equal(OutputPlanIssue.FactsUnavailable, OutputPlanBuilder.Build(selection, rows).Issue);
        Assert.Equal(OutputPlanIssue.FactsUnavailable, OutputPlanReview.Review(selection, OutputFactsReadResult.TimedOut()).Issue);
        Assert.Equal(OutputPlanIssue.FactsUnavailable, OutputPlanReview.Review(selection, OutputFactsReadResult.Unavailable()).Issue);
    }

    [Fact]
    public void SelectedMembershipProjectsCurrentOrderAndRetainsCapturedOptions()
    {
        var item = OutputFixtures.Paged(); var graph = item.Editing!;
        var changed = graph.Pages[0] with { Color = EditingColorMode.Grayscale, AnnotationOutput = EditingAnnotationOutput.Remove, StampOutput = EditingStampOutput.Remove };
        item = item with
        {
            Editing = graph with { Pages = graph.Pages.SetItem(0, changed) },
            PageChoice = OutputPageChoice.Selected,
            SelectedPageIds = [graph.Pages[2].Id, graph.Pages[0].Id]
        };
        var plan = OutputFixtures.Plan(item).Items[0];
        Assert.Equal(new[] { 2, 1 }, plan.Pages.Select(page => page.SourcePageIndex)); Assert.Equal(changed, plan.Pages[0]);
        item = item with { Editing = item.Editing! with { Pages = [] } };
        Assert.Equal(2, plan.Pages.Length); Assert.Equal(EditingOutputFormat.Pdf, plan.Format);
    }

    [Theory]
    [InlineData("duplicate", OutputPlanIssue.DuplicateIdentity)]
    [InlineData("unknown", OutputPlanIssue.InvalidPage)]
    [InlineData("excluded", OutputPlanIssue.InvalidPage)]
    [InlineData("out-of-range", OutputPlanIssue.InvalidPage)]
    [InlineData("empty", OutputPlanIssue.EmptyOutput)]
    public void InvalidPagesHaveTypedRefusals(string change, OutputPlanIssue expected)
    {
        var item = OutputFixtures.Paged(); var page = item.Editing!.Pages[0];
        item = item with { PageChoice = OutputPageChoice.Selected, SelectedPageIds = [page.Id] };
        item = change switch
        {
            "duplicate" => item with { SelectedPageIds = [page.Id, page.Id] },
            "unknown" => item with { SelectedPageIds = [Guid.NewGuid()] },
            "excluded" => item with { Editing = item.Editing with { Pages = item.Editing.Pages.SetItem(0, page with { IsIncluded = false }) } },
            "out-of-range" => item with { Editing = item.Editing with { Pages = item.Editing.Pages.SetItem(0, page with { SourcePageIndex = 3 }) } },
            _ => item with { SelectedPageIds = [] }
        };
        Assert.Equal(expected, OutputPlanBuilder.Build(OutputFixtures.Selection(item), [item.CapturedFacts]).Issue);
    }

    [Fact]
    public void DirectDownloadFragmentRemainsGatedAndPrintFragmentStillNeedsB16()
    {
        var item = OutputFixtures.Paged(); var page = item.Editing!.Pages[0];
        item = item with { PageChoice = OutputPageChoice.Fragment, Fragment = new(page.Id, new(1, 1, 30, 40)) };
        var selection = OutputFixtures.Selection(item);
        Assert.Equal(OutputPlanIssue.DirectFragmentUnsupported, OutputPlanBuilder.Build(selection, [item.CapturedFacts]).Issue);
        Assert.Equal(OutputPlanIssue.PrintContractRequired, OutputPlanBuilder.Build(selection with { Transport = OutputTransport.Print }, [item.CapturedFacts]).Issue);
    }

    [Fact]
    public void NamesReasonsOrderAndMetadataBoundsArePreservedWithoutFilesystemPolicy()
    {
        var first = OutputFixtures.Local("CON"); var second = OutputFixtures.Local("письмо.pdf");
        first = first with { Name = first.Name with { RawRequestedName = " custom.pdf ", UseAutomaticName = false } };
        var selection = OutputFixtures.Selection(second, first);
        var plan = OutputPlanBuilder.Build(selection, [first.CapturedFacts, second.CapturedFacts]).Plan!;
        Assert.Equal(new[] { "письмо.pdf.bin", " custom.pdf .bin" }, plan.Items.Select(item => item.LogicalFileName));
        Assert.Equal(selection.RawReason, plan.RawReason);
        Assert.Equal(OutputPlanIssue.ReasonRequired, OutputPlanBuilder.Build(selection with { RawReason = " a " }, [first.CapturedFacts, second.CapturedFacts]).Issue);
        Assert.Equal(OutputPlanIssue.CapacityExceeded, OutputPlanBuilder.Build(selection with { Items = [.. Enumerable.Repeat(first, OutputPlanBuilder.MaximumItems + 1)] }, []).Issue);
        Assert.Equal(OutputPlanIssue.CapacityExceeded, OutputPlanBuilder.Build(selection with { RawReason = new('x', OutputPlanBuilder.MaximumStringCharacters + 1) }, []).Issue);
        Assert.Equal(OutputPlanIssue.UnsafeLogicalName, OutputPlanBuilder.Build(OutputFixtures.Selection(first with { Name = first.Name with { RawRequestedName = "../escape" } }), [first.CapturedFacts]).Issue);
    }

    [Theory]
    [InlineData(DiskOutputStatus.Cancelled, DiskOutputIssue.DiskFull)]
    [InlineData(DiskOutputStatus.Skipped, DiskOutputIssue.RightsDenied)]
    [InlineData(DiskOutputStatus.Failed, DiskOutputIssue.Cancelled)]
    [InlineData(DiskOutputStatus.Unknown, DiskOutputIssue.DiskFull)]
    public void MisleadingOutcomeCombinationsAreRejected(DiskOutputStatus status, DiskOutputIssue issue) =>
        Assert.Throws<ArgumentException>(() => DiskPublicationOutcome.WithoutPublication(status, issue));

    [Fact]
    public void PageCapacityAndOriginalFileContradictionsAreNotSilentlyTruncatedOrConverted()
    {
        var paged = OutputFixtures.Paged();
        var excessive = paged with { Editing = paged.Editing! with { Pages = [.. Enumerable.Repeat(paged.Editing.Pages[0], OutputPlanBuilder.MaximumPages + 1)] } };
        Assert.Equal(OutputPlanIssue.CapacityExceeded, OutputPlanBuilder.Build(OutputFixtures.Selection(excessive), [excessive.CapturedFacts]).Issue);
        var original = OutputFixtures.Local() with { Editing = paged.Editing };
        Assert.Equal(OutputPlanIssue.InvalidShape, OutputPlanBuilder.Build(OutputFixtures.Selection(original), [original.CapturedFacts]).Issue);
        var plan = OutputFixtures.Plan(OutputFixtures.Local());
        Assert.Throws<ArgumentException>(() => new DiskOutputRequest(Guid.Empty, plan, new(Guid.NewGuid())));
        Assert.Throws<ArgumentException>(() => new DiskOutputRequest(Guid.NewGuid(), plan, new(Guid.NewGuid()), (DiskOutputCollisionIntent)77));
    }
}
