using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    [STAThread] static int Main(string[] args){
        if(args.Length!=3)return 2;string root=Path.GetFullPath(args[0]),worker=Path.GetFullPath(args[1]);if(Hash(worker)!=args[2])return 3;Directory.CreateDirectory(root);
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var window=new Window{Title="Owned independent displayed PDF proof",Width=900,Height=650};int code=1;var receipts=new List<object>();string? failure=null;
        window.Loaded+=async(_,_)=>{try{await Run(window,root,worker,receipts);code=0;}catch(Exception error){failure=error.ToString();}finally{File.WriteAllText(Path.Combine(root,"displayed-pdf.json"),JsonSerializer.Serialize(new{Passed=code==0,Failure=failure,WorkerSha256=Hash(worker),ActualWpfSource=true,ActualPublishedBitmap=true,SimulatedMetadataAuthorization=true,IndependentAnalyticalPdf=true,Sql=false,PhysicalCompositor=false,Receipts=receipts},new JsonSerializerOptions{WriteIndented=true}));window.Close();app.Shutdown(code);}};
        app.Run(window);return code;
    }
    static async Task Run(Window window,string root,string worker,List<object> receipts){
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(100));var token=deadline.Token;
        string archive=Path.Combine(root,"archive"),source=Path.Combine(archive,"0000","00000010.pdf");Directory.CreateDirectory(Path.GetDirectoryName(source)!);AnalyticPdf.Write(source);string original=Hash(source);
        var at=new DateTime(2026,10,1);var image=new DocumentImageMetadata(10,1,at,1,at,1,1,at,1,"PDF",2,new FileInfo(source).Length,null,"");
        var fixtureType=typeof(DocView.Tests.DocumentEditorViewModelTests).Assembly.GetType("DocView.Tests.EditingFixture",true)!;var fixture=Activator.CreateInstance(fixtureType,BindingFlags.NonPublic|BindingFlags.Instance,null,[null],null)!;
        object Field(string name)=>fixtureType.GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(fixture)!;
        ((SimulatedDocumentContent)Field("Content")).Set(new(1,10,false,[image]));var old=(DocumentEditingSessionFactory)Field("Factory");var access=(DocumentEditingAccessService)typeof(DocumentEditingSessionFactory).GetFields(BindingFlags.NonPublic|BindingFlags.Instance).Single(f=>f.FieldType==typeof(DocumentEditingAccessService)).GetValue(old)!;
        await using var provider=new ProcessEditingArtifactProvider(Path.Combine(root,"editing"),worker,new Copies(archive),NullLogger<ProcessEditingArtifactProvider>.Instance,1251);
        var factory=new DocumentEditingSessionFactory(access,provider,provider,provider,(IEditingAnnotationAuthorReader)fixture,NullLogger<DocumentEditingSessionFactory>.Instance,NullLogger<DocumentEditingSession>.Instance);
        await using var registry=new DocumentEditingOwnerRegistry(factory,NullLogger<DocumentEditingOwnerRegistry>.Instance);await using var host=new DocumentEditingHostService(registry,new Discard(),NullLogger<DocumentEditingHostService>.Instance);
        await using var editor=new DocumentEditorViewModel(await host.AcquireAsync(new((DocumentReadContext)Field("Origin"),image),token),NullLogger<DocumentEditorViewModel>.Instance);
        var type=typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorSurface",true)!;
        Func<DocumentEditorViewModel,bool,CancellationToken,Task> output=(_,_,_)=>throw new InvalidOperationException("No output commands in display reference");
        var surface=(FrameworkElement)type.GetConstructors(BindingFlags.NonPublic|BindingFlags.Instance).Single().Invoke([editor,NullLoggerFactory.Instance,null,null,null,output,output,output,output,null,null]);window.Content=surface;
        var scroller=(ScrollViewer)type.GetField("scroll",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(surface)!;
        var viewport=(EditorViewportLoadCoordinator)type.GetField("viewport",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(surface)!;
        var page=type.GetField("page",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(surface)!;
        var displayed=(Image)page.GetType().GetField("detailImage",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(page)!;
        try{
            await Ready(()=>editor.CanEdit&&editor.Frame is not null);await editor.DisplayScaleCommand.ExecuteAsync(8d);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout,DispatcherPriority.Loaded);Pan(10,30);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout,DispatcherPriority.Loaded);await Ready(()=>!viewport.IsWorking&&editor.CurrentRenderedDetail is not null&&displayed.Source is BitmapSource);
            Capture("initial",true);
            for(int i=0;i<5;i++)Pan(15+i*5,52+i*5);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout,DispatcherPriority.Loaded);
            await Ready(()=>!viewport.IsWorking&&editor.CurrentRenderedDetail is not null&&editor.CurrentDetailViewport is {} p&&p.Placement.X<=scroller.HorizontalOffset+.001&&p.Placement.Right>=scroller.HorizontalOffset+scroller.ViewportWidth-.001&&p.Placement.Y<=scroller.VerticalOffset+.001&&p.Placement.Bottom>=scroller.VerticalOffset+scroller.ViewportHeight-.001);
            Capture("latest-pan",false);
            Pan(10,30);await window.Dispatcher.InvokeAsync(window.UpdateLayout,DispatcherPriority.Loaded);await Ready(()=>!viewport.IsWorking&&editor.CurrentDetailViewport is {} p&&Math.Abs(p.Source.X-10)<.1&&Math.Abs(p.Source.Y-30)<.1);Capture("returned",true);
            await Ready(()=>editor.ActiveAnnotations is not null);
            var marker=editor.CreateAnnotationIntent(EditingAnnotationKind.Marker,new(14,34,18,6),new(0xffff0000,0xffff0000));
            await editor.AddAnnotationCommand.ExecuteAsync(marker);await Ready(()=>!viewport.IsWorking&&editor.CurrentRenderedDetail?.GraphRevision==editor.State!.Graph.Revision&&editor.VisibleAnnotations.Any(m=>m.Id==marker.Mark.Id));
            Capture("added-red-marker",true,true);
            await editor.UndoCommand.ExecuteAsync(null);await Ready(()=>!viewport.IsWorking&&editor.CurrentRenderedDetail?.GraphRevision==editor.State!.Graph.Revision&&!editor.VisibleAnnotations.Any(m=>m.Id==marker.Mark.Id));Capture("undo-marker",true);
        }finally{await ((IAsyncDisposable)surface).DisposeAsync();window.Content=null;}
        long generation=editor.DetailGeneration;await Task.Delay(250,token);if(editor.DetailGeneration!=generation)throw new InvalidOperationException("GenerationChangedAfterOwnedViewDrain");if(Hash(source)!=original)throw new InvalidOperationException("FixtureModified");
        receipts.Add(new{Phase="closed",SourceSha256=original,DetailGeneration=generation,OwnViewDrained=true});
        void Pan(double x,double y){var layout=editor.DisplayLayout??throw new InvalidOperationException("DisplayLayoutMissing");scroller.ScrollToHorizontalOffset(x*layout.Width/192);scroller.ScrollToVerticalOffset(y*layout.Height/144);}
        async Task Ready(Func<bool> condition,[System.Runtime.CompilerServices.CallerArgumentExpression("condition")]string expectation=""){
            while(!condition()){
                File.WriteAllText(Path.Combine(root,"wait-state.json"),JsonSerializer.Serialize(new{Expectation=expectation,editor.CanEdit,HasOverview=editor.Frame is not null,HasDetail=editor.CurrentRenderedDetail is not null,viewport.IsWorking,HasActualBitmap=displayed.Source is BitmapSource,Viewport=editor.CurrentDetailViewport,scroller.HorizontalOffset,scroller.VerticalOffset,scroller.ViewportWidth,scroller.ViewportHeight,scroller.ScrollableWidth,scroller.ScrollableHeight}));
                token.ThrowIfCancellationRequested();await Task.Delay(100,token);
            }await window.Dispatcher.InvokeAsync(window.UpdateLayout,DispatcherPriority.Loaded);
        }
        void Capture(string phase,bool requireGlyph,bool marker=false){
            var detail=editor.CurrentRenderedDetail??throw new InvalidOperationException("DetailMissing");var region=detail.SourceRegion??throw new InvalidOperationException("RegionMissing");var bitmap=displayed.Source as BitmapSource??throw new InvalidOperationException("ActualWpfBitmapMissing");
            if(!bitmap.IsFrozen||detail.Page!=editor.ActivePage!.Id||detail.GraphRevision!=editor.State!.Graph.Revision||bitmap.PixelWidth!=detail.Frame.Width||bitmap.PixelHeight!=detail.Frame.Height)throw new InvalidOperationException("PublicationIdentityMismatch");
            var pixels=new byte[checked(bitmap.PixelWidth*bitmap.PixelHeight*4)];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
            var score=AnalyticPdf.Compare(pixels,bitmap.PixelWidth,bitmap.PixelHeight,region.X,region.Y,region.Width,region.Height,marker);
            receipts.Add(new{Phase=phase,ActualBitmapSha256=Convert.ToHexString(SHA256.HashData(pixels)),bitmap.PixelWidth,bitmap.PixelHeight,bitmap.IsFrozen,detail.Page,detail.GraphRevision,DetailGeneration=editor.DetailGeneration,SourceRegion=region,Placement=editor.CurrentDetailViewport!.Placement,score,Reference="Source-authored rectangles and Type3 H glyph; one-pixel edge mask, tolerance1 fixed before product observation"});
            if(score.Errors!=0||score.Checked<100||requireGlyph&&score.GlyphSamples<20)throw new InvalidOperationException("IndependentDisplayedPdfMismatch:"+JsonSerializer.Serialize(score));
            if(marker&&(score.MarkerSamples<20||AnalyticPdf.Compare(pixels,bitmap.PixelWidth,bitmap.PixelHeight,region.X,region.Y,region.Width,region.Height,false).Errors==0))throw new InvalidOperationException("LostMarkerNegativeNotDetected");
            if(requireGlyph){var missing=(byte[])pixels.Clone();for(int i=0;i<missing.Length;i+=4){missing[i]=missing[i+1]=missing[i+2]=255;}if(AnalyticPdf.Compare(missing,bitmap.PixelWidth,bitmap.PixelHeight,region.X,region.Y,region.Width,region.Height).Errors==0)throw new InvalidOperationException("BlankLostGlyphNegativeNotDetected");}
        }
    }
    sealed class Copies(string root):IArchiveLocationProvider{public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext c,int d,int i,CancellationToken ct){ct.ThrowIfCancellationRequested();return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1,"Synthetic analytical PDF",root,true)]);}}
    sealed class Discard:IEditingDraftInteraction{public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview r,CancellationToken ct)=>Task.FromResult(EditingDraftChoice.Discard);}
    static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file));}
}

internal static class AnalyticPdf
{
    // PDF bottom-left coordinates. H is a real Type3 text glyph with explicitly known outlines.
    static readonly (double X,double Y,double W,double H,bool Glyph)[] shapes=[(32,48,64,32,false),(20,90,2.88,19.2,true),(31.52,90,2.88,19.2,true),(22.88,98.16,8.64,2.88,true)];
    internal sealed record Score(int Checked,int Errors,int GlyphSamples,int MaskedEdgePixels,int MarkerSamples);
    internal static Score Compare(byte[] bgra,int width,int height,double x0,double y0,double rw,double rh,bool marker=false){
        int count=0,errors=0,glyph=0,masked=0,marks=0;double dx=rw/width,dy=rh/height;
        for(int y=0;y<height;y++)for(int x=0;x<width;x++){
            double sx=x0+(x+.5)*dx,sy=144-(y0+(y+.5)*dy);bool edge=false,black=false,isGlyph=false;
            foreach(var r in shapes){if(sx>=r.X-dx&&sx<=r.X+r.W+dx&&sy>=r.Y-dy&&sy<=r.Y+r.H+dy&&(Math.Abs(sx-r.X)<=dx||Math.Abs(sx-r.X-r.W)<=dx||Math.Abs(sy-r.Y)<=dy||Math.Abs(sy-r.Y-r.H)<=dy))edge=true;if(sx>r.X&&sx<r.X+r.W&&sy>r.Y&&sy<r.Y+r.H){black=true;isGlyph|=r.Glyph;}}
            bool red=marker&&sx>14&&sx<32&&sy>104&&sy<110;
            if(marker&&sx>=14-dx&&sx<=32+dx&&sy>=104-dy&&sy<=110+dy&&(Math.Abs(sx-14)<=dx||Math.Abs(sx-32)<=dx||Math.Abs(sy-104)<=dy||Math.Abs(sy-110)<=dy))edge=true;
            if(edge){masked++;continue;}int expected=black?0:255,offset=(y*width+x)*4;count++;if(isGlyph&&!red)glyph++;if(red)marks++;int blue=red?0:expected,green=blue,redChannel=red?255:expected;if(Math.Abs(bgra[offset]-blue)>1||Math.Abs(bgra[offset+1]-green)>1||Math.Abs(bgra[offset+2]-redChannel)>1||bgra[offset+3]!=255)errors++;
        }return new(count,errors,glyph,masked,marks);
    }
    internal static void Write(string path){
        using var file=new FileStream(path,FileMode.CreateNew);var offsets=new List<long>{0};void Text(string s)=>file.Write(Encoding.ASCII.GetBytes(s));void Obj(int id,string body){offsets.Add(file.Position);Text(id+" 0 obj\n"+body+"\nendobj\n");}string Stream(string s)=>"<< /Length "+Encoding.ASCII.GetByteCount(s)+" >>\nstream\n"+s+"endstream";
        Text("%PDF-1.4\n");Obj(1,"<< /Type /Catalog /Pages 2 0 R >>");Obj(2,"<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>");foreach(int id in new[]{3,4})Obj(id,"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 192 144] /Resources << /Font << /F1 6 0 R >> >> /Contents 5 0 R >>");Obj(5,Stream("0 g 32 48 64 32 re f\nBT /F1 24 Tf 20 90 Td (H) Tj ET\n"));Obj(6,"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 600 800] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << /H 7 0 R >> /Encoding << /Type /Encoding /Differences [72 /H] >> /FirstChar 72 /LastChar 72 /Widths [600] /Resources << >> >>");Obj(7,Stream("600 0 0 0 600 800 d1\n0 0 120 800 re f 480 0 120 800 re f 120 340 360 120 re f\n"));long xref=file.Position;Text("xref\n0 8\n0000000000 65535 f \n");foreach(long offset in offsets.Skip(1))Text(offset.ToString("D10")+" 00000 n \n");Text("trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
    }
}
