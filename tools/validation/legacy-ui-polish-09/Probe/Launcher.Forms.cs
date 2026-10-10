using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using DocView.Application;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static async Task FormCases()
    {
        var rows = new List<object>();
        foreach (string variant in new[] { "unsupported", "supported-child", "renderer-failure", "cancel-renderer" })
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var portsType = typeof(DocView.Tests.ElectronicFormPrintTests).GetNestedType("Ports", BindingFlags.NonPublic)!;
            var ports = Activator.CreateInstance(portsType, flags, null, [], null)!;
            var facts = (ElectronicFormPrintFacts)portsType.GetField("Current", flags)!.GetValue(ports)!;
            var renderer = new ControlledFormRenderer((IElectronicFormPrintRenderer)ports, variant);
            int children = 0, childCloses = 0, releases = 0;
            var desktop = new NativeElectronicFormPrintDesktop((IElectronicFormPrintFactsReader)ports, renderer,
                (IEditingArtifactRenderer)ports, (IPrinterCatalog)ports, false, _ => variant != "unsupported",
                (owner, _, _, _, _) =>
                {
                    children++; var child = new Window { Owner = owner, Width = 240, Height = 110, Title = "Controlled settings: no printer submission" };
                    child.Closed += (_, _) => childCloses++; return Task.FromResult(child);
                }, NullLoggerFactory.Instance, () => { releases++; return ValueTask.CompletedTask; });
            var owner = new Window { Width = 240, Height = 110, Title = "Owned form fixture" }; owner.Show();
            var chooser = await desktop.CreateAsync(owner, facts.Origin, facts.Document.DocumentId, facts.Document.ActorId, default);
            chooser.Show(); scenario = "b-form-" + variant;
            if (variant == "unsupported") await CaptureOwnedAsync(chooser);
            else
            {
                var model = (ElectronicFormPrintChoiceViewModel)chooser.DataContext;
                var opening = model.OpenAsync();
                if (variant == "cancel-renderer") { await renderer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3)); model.Cancel(); }
                await opening.WaitAsync(TimeSpan.FromSeconds(5));
                await SettleAsync(chooser); Capture(chooser, "outcome");
                if ((variant == "supported-child") != (children == 1)) throw new InvalidDataException("Controlled child outcome mismatch.");
            }
            if (chooser.IsVisible) chooser.Close();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (chooser.IsVisible) await Task.Delay(20, deadline.Token);
            if (children != childCloses || releases != 1) throw new InvalidDataException("Form child/resource lifecycle mismatch.");
            owner.Close();
            int leaseReleases = (int)portsType.GetField("Lease", flags)!.GetValue(ports)!.GetType().GetField("Releases", flags)!.GetValue(portsType.GetField("Lease", flags)!.GetValue(ports))!;
            if (variant == "supported-child" && leaseReleases != 1) throw new InvalidDataException("Preparation not released exactly once.");
            rows.Add(new { Variant = variant, Children = children, ChildCloses = childCloses, Releases = releases, LeaseReleases = leaseReleases, PhysicalOutput = false });
        }
        File.WriteAllText(Path.Combine(directory, "form-close-matrix.json"), JsonSerializer.Serialize(rows));
    }
    private sealed class ControlledFormRenderer(IElectronicFormPrintRenderer inner, string variant) : IElectronicFormPrintRenderer
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<IElectronicFormPrintArtifact> RenderAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, CancellationToken token)
        {
            Entered.TrySetResult();
            if (variant == "renderer-failure") throw new IOException("Synthetic renderer failure.");
            if (variant == "cancel-renderer") await new TaskCompletionSource().Task.WaitAsync(token);
            return await inner.RenderAsync(facts, template, token);
        }
    }
}
