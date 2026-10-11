using System.Text.Json;

internal sealed record ExpectedAction(string Action, string Document, string Requirement = "REQUIRED");
internal sealed record AcceptanceReceipt(bool AllRequiredActionsPassed, string[] Missing, string[] Failed, string[] Unexpected, bool Comparable);
internal static class AcceptanceManifest
{
    internal static ExpectedAction[] Build(Route route, bool incoming)
    {
        var plan = new List<ExpectedAction> { new("startup", "stand"), new("startup-news-close", "stand", "OPTIONAL_DECLARED") };
        if(route.Module=="CloseLifecycle"){
            string document=route.Documents.Single().Id.ToString();
            for(int cycle=1;cycle<=route.CloseIterations;cycle++){plan.Add(new("close-during-page-load-"+cycle,document));plan.Add(new("reopen-after-close-"+cycle,document));}
            plan.Add(new("document-close",document));plan.Add(new("primary-close","stand"));return plan.ToArray();
        }
        if(route.Module is "OutputMenus" or "OutputGuards"){
            string document=route.Documents.Single().Id.ToString();plan.Add(new("editor-open",document));plan.Add(new("editor-page-selection",document));
            foreach(string surface in new[]{"Page","Thumbnail"}){
                if(route.Module=="OutputMenus")foreach(string group in new[]{"Download","Print"})foreach(string scope in new[]{"Selected","All"})plan.Add(new("output-menu-"+surface+"-"+group+"-"+scope,document));
                plan.Add(new("output-guard-empty-"+surface,document));plan.Add(new("output-guard-revision-"+surface,document));
            }
            if(route.Module=="OutputMenus"&&route.TemporaryExport)foreach(string scope in new[]{"Selected","All"})plan.Add(new("output-content-"+scope,document));
            plan.Add(new("editor-return",document));plan.Add(new("document-close",document));plan.Add(new("primary-close","stand"));return plan.ToArray();
        }
        if(route.Module=="PhysicalResize"){
            string document=route.Documents.Single().Id.ToString();plan.Add(new("physical-window-placement",document));
            if(route.PhysicalSurface=="Editor")plan.Add(new("editor-open",document));
            plan.Add(new(route.PhysicalSurface=="Preview"?"preview-mouse-resize-release-cancel":"editor-mouse-resize-release-cancel",document));
            if(route.PhysicalSurface=="Editor")plan.Add(new("editor-return",document));
            plan.Add(new("physical-final-frame-identity",document));plan.Add(new("document-close",document));plan.Add(new("primary-close","stand"));return plan.ToArray();
        }
        foreach (var id in route.FolderAutomationIds ?? []) plan.Add(new("folder-navigation", id));
        foreach (var action in new[] { "main-panel-width-resize-restore", "main-panel-height-resize-restore", "search-open-cancel", "search-by-id-draft-cancel" }) plan.Add(new(action, "stand"));
        foreach(string action in new[]{"main-drag-close-owned-document","main-drag-reopen-owned-document"})plan.Add(new(action,"stand"));
        if(route.MouseResize)foreach(string action in new[]{"main-panel-mouse-width","main-panel-mouse-height","main-frame-mouse-resize"})plan.Add(new(action,"stand"));
        foreach (var id in new[] { "Menu.DocumentLoadSettings", "Menu.LinkSettings", "Menu.Language" }) plan.Add(new("settings-read-cancel", id));
        string[] perDocument = ["window-size", "properties-read-cancel", "viewport-resize-restore", "last-page", "middle-page", "first-page", "zoom-in", "zoom-out", "rotate-restore", "thumbnails-scroll", "thumbnail-grid-width-reflow-scroll-restore", "editor-open", "editor-page-selection", "editor-flip-undo-redo", "editor-color-change-undo", "editor-download-chooser-cancel", "editor-print-chooser-cancel", "editor-return", "close-during-page-load", "document-reopen-after-cancel", "document-close"];
        foreach (var document in route.Documents)
        {
            if (document.ExpectRefusal) { plan.Add(new("invalid-source-refusal", document.Id.ToString(), "EXPECTED_NEGATIVE")); continue; }
            if (document.Id != route.Documents[0].Id) plan.Add(new("open", document.Id.ToString()));
            foreach (string action in perDocument) plan.Add(new(action, document.Id.ToString()));
            if(route.TemporaryExport)plan.Add(new("temporary-convert-reopen-content",document.Id.ToString()));
            if(route.MouseResize){plan.Add(new("preview-mouse-resize-release-cancel",document.Id.ToString()));plan.Add(new("editor-mouse-resize-release-cancel",document.Id.ToString()));plan.Add(new("document-frame-mouse-resize",document.Id.ToString()));}
        }
        if (incoming) foreach (string action in new[] { "import-existing-1000-preview", "incoming-cancel-close" }) plan.Add(new(action, "existing-1000-TIFF"));
        plan.Add(new("primary-close", "stand"));
        return plan.ToArray();
    }
    internal static AcceptanceReceipt Evaluate(IEnumerable<ExpectedAction> expected, IEnumerable<Step> actual, bool comparable)
    {
        var remaining = actual.ToList(); var missing = new List<string>(); var failed = new List<string>();
        foreach (var item in expected)
        {
            var step = remaining.FirstOrDefault(s => s.Action == item.Action && s.Document == item.Document);
            string key = item.Action + "/" + item.Document;
            if (step is null) { missing.Add(key); continue; }
            remaining.Remove(step);
            bool valid = step.Outcome == "PASS" || (item.Requirement == "OPTIONAL_DECLARED" && step.Outcome == "NOT_APPLICABLE");
            if (!valid || step.Requirement != item.Requirement) failed.Add(key + ":" + step.Outcome);
        }
        var unexpected = remaining.Where(s => s.Requirement != "RECOVERY").Select(s => s.Action + "/" + s.Document).ToArray();
        return new(missing.Count == 0 && failed.Count == 0 && unexpected.Length == 0 && comparable, missing.ToArray(), failed.ToArray(), unexpected, comparable);
    }
    internal static int SelfTest()
    {
        var lifecycle=Build(new Route([new RouteDocument(122,2,"TIF","fixture")],MouseResize:false,TemporaryExport:false,Module:"CloseLifecycle",CloseIterations:3),false);
        if(lifecycle.Length!=10||lifecycle.Count(x=>x.Action.StartsWith("close-during-page-load-"))!=3||lifecycle.Count(x=>x.Action.StartsWith("reopen-after-close-"))!=3)throw new Exception("Close diagnostic omitted a lifecycle boundary");
        var output=Build(new Route([new RouteDocument(125,3,"PDF","fixture")],MouseResize:false,Module:"OutputMenus"),false);
        var guards=Build(new Route([new RouteDocument(125,3,"PDF","fixture")],MouseResize:false,Module:"OutputGuards"),false);
        if(guards.Count(x=>x.Action.StartsWith("output-guard-"))!=4||guards.Any(x=>x.Action.StartsWith("output-menu-")||x.Action.StartsWith("output-content-")))throw new Exception("Focused guard manifest differs from its declared scope");
        if(output.Count(x=>x.Action.StartsWith("output-menu-"))!=8||output.Count(x=>x.Action.StartsWith("output-guard-"))!=4||output.Count(x=>x.Action.StartsWith("output-content-"))!=2||output.Any(x=>x.Action.Contains("mouse",StringComparison.Ordinal)))throw new Exception("Output manifest omitted a context/scope/guard or included unrelated mouse work");
        var physical=Build(new Route([new RouteDocument(125,3,"PDF","fixture")],Module:"PhysicalResize"),false);
        if(physical.Length!=7||physical.Any(x=>x.Action=="search-open-cancel")||!physical.Any(x=>x.Action=="physical-final-frame-identity"))throw new Exception("Focused physical manifest silently included unrelated steps or omitted restored frame identity");
        var core=Build(new Route([new RouteDocument(125,3,"PDF","fixture")],MouseResize:false,Module:"CoreGui"),false);
        if(core.Any(x=>x.Action.Contains("mouse",StringComparison.Ordinal))||!core.Any(x=>x.Action=="search-open-cancel"))throw new Exception("Core module included physical input or omitted search");
        foreach (bool mouse in new[] { false, true })
        {
            var actions = Build(new Route([new RouteDocument(1, 1, "TIF", "fixture")], MouseResize: mouse,Module:mouse?"Full":"CoreGui"), false);
            foreach (string action in new[] { "main-drag-close-owned-document", "main-drag-reopen-owned-document" })
                if (actions.Count(x => x.Action == action) != 1) throw new InvalidOperationException("Main input must close and reopen the owned document regardless of mouse route");
            if (actions.Any(x => x.Action == "main-panel-mouse-width") != mouse) throw new InvalidOperationException("Mouse route manifest mismatch");
        }
        Step S(string outcome, string requirement = "REQUIRED") => new("test", "fixture", "expected", outcome, "", 1, 1, 1, 1, requirement);
        ExpectedAction[] required = [new("test", "fixture")];
        foreach (string outcome in new[] { "UNAVAILABLE", "SKIP", "ERROR", "TIMEOUT", "SETUP_BLOCKED", "NOT_APPLICABLE" })
            if (Evaluate(required, [S(outcome)], true).AllRequiredActionsPassed) throw new InvalidOperationException("False required PASS: " + outcome);
        if (Evaluate(required, [], true).AllRequiredActionsPassed) throw new InvalidOperationException("Missing step hidden");
        if (Evaluate(required, [S("PASS")], false).AllRequiredActionsPassed) throw new InvalidOperationException("Failed restore hidden");
        if (!Evaluate(required, [S("PASS")], true).AllRequiredActionsPassed) throw new InvalidOperationException("Genuine success rejected");
        if (!Evaluate([new("test", "fixture", "OPTIONAL_DECLARED")], [S("NOT_APPLICABLE", "OPTIONAL_DECLARED")], true).AllRequiredActionsPassed) throw new InvalidOperationException("Declared optional absence rejected");
        if (Evaluate([new("test", "fixture", "EXPECTED_NEGATIVE")], [S("ERROR", "EXPECTED_NEGATIVE")], true).AllRequiredActionsPassed) throw new InvalidOperationException("Negative refusal exception became proof");
        Console.WriteLine("PASS: unavailable/missing/skip/unrestored state cannot pass; optional declaration and negative verification distinct");
        return 0;
    }
}
