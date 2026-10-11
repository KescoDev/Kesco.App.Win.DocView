using System.Buffers.Binary;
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
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var window=new Window{Title="Owned independent displayed Wang proof",Width=900,Height=650};int code=1;string? failure=null;var receipts=new List<object>();
        window.Loaded+=async(_,_)=>{try{await Run(window,root,worker,receipts);code=0;}catch(Exception e){failure=e.ToString();}finally{File.WriteAllText(Path.Combine(root,"displayed-wang.json"),JsonSerializer.Serialize(new{Passed=code==0,Failure=failure,WorkerSha256=Hash(worker),ActualWpfSource=true,ActualPublishedBitmap=receipts.Count>0,IndependentRawTiffAndWang=true,SimulatedMetadataAuthorization=true,Sql=false,PhysicalCompositor=false,Receipts=receipts},new JsonSerializerOptions{WriteIndented=true}));window.Close();app.Shutdown(code);}};
        app.Run(window);return code;
    }
    static async Task Run(Window window,string root,string worker,List<object> receipts){
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(100));var token=deadline.Token;
        string archive=Path.Combine(root,"archive"),source=Path.Combine(archive,"0000","00000010.tif");Directory.CreateDirectory(Path.GetDirectoryName(source)!);IndependentWang.Write(source);string original=Hash(source);
        var at=new DateTime(2026,10,1);var image=new DocumentImageMetadata(10,1,at,1,at,1,1,at,1,"TIF",1,new FileInfo(source).Length,null,"");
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
        var page=type.GetField("page",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(surface)!;
        var displayed=(Image)page.GetType().GetField("image",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(page)!;
        try{
            while(!editor.CanEdit||editor.Frame is null||editor.ActiveAnnotations is null||displayed.Source is not BitmapSource){token.ThrowIfCancellationRequested();await Task.Delay(100,token);}
            await window.Dispatcher.InvokeAsync(window.UpdateLayout,DispatcherPriority.Loaded);
            var imported=editor.VisibleAnnotations.Single();
            if(imported.Kind!=EditingAnnotationKind.Image||imported.CanEdit||imported.Bounds!=new EditingRectangle(16,20,24,32))throw new InvalidOperationException("IndependentWangImportGeometryMismatch");
            var bitmap=(BitmapSource)displayed.Source;var frame=editor.Frame!;
            if(!bitmap.IsFrozen||bitmap.PixelWidth!=frame.Width||bitmap.PixelHeight!=frame.Height)throw new InvalidOperationException("ActualWpfPublicationMismatch");
            byte[] pixels=new byte[checked(bitmap.PixelWidth*bitmap.PixelHeight*4)];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
            var score=IndependentWang.Compare(pixels,bitmap.PixelWidth,bitmap.PixelHeight);
            receipts.Add(new{Phase="imported-DIB",ActualBitmapSha256=Convert.ToHexString(SHA256.HashData(pixels)),bitmap.PixelWidth,bitmap.PixelHeight,bitmap.IsFrozen,Page=editor.ActivePage!.Id,Revision=editor.State!.Graph.Revision,imported.Bounds,score,Reference="Independent uncompressed classic TIFF and literal legacy Wang/DIB quadrants; fixed interior masks, channel tolerance1; white DIB key must retain gray source"});
            if(score.Errors!=0||score.Checked<100||score.Red<4||score.Green<4||score.Blue<4||score.TransparentKey<4)throw new InvalidOperationException("IndependentDisplayedWangMismatch:"+JsonSerializer.Serialize(score));
            byte[] missing=Enumerable.Repeat((byte)96,pixels.Length).ToArray();for(int i=3;i<missing.Length;i+=4)missing[i]=255;
            if(IndependentWang.Compare(missing,bitmap.PixelWidth,bitmap.PixelHeight).Errors==0)throw new InvalidOperationException("MissingWangNegativeNotDetected");
            var swapped=(byte[])pixels.Clone();for(int i=0;i<swapped.Length;i+=4)(swapped[i+1],swapped[i+2])=(swapped[i+2],swapped[i+1]);
            if(IndependentWang.Compare(swapped,bitmap.PixelWidth,bitmap.PixelHeight).Errors==0)throw new InvalidOperationException("WrongWangColorNegativeNotDetected");
            receipts.Add(new{Phase="negative-controls",MissingImageDetected=true,SwappedColorsDetected=true,ThresholdChangedAfterObservation=false});
        }finally{await ((IAsyncDisposable)surface).DisposeAsync();window.Content=null;}
        long generation=editor.DetailGeneration;await Task.Delay(250,token);if(editor.DetailGeneration!=generation||Hash(source)!=original)throw new InvalidOperationException("WangSourceOrGenerationChangedAfterClose");
        receipts.Add(new{Phase="closed",SourceSha256=original,DetailGeneration=generation,OwnViewDrained=true});
    }
    sealed class Copies(string root):IArchiveLocationProvider{public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext c,int d,int i,CancellationToken ct){ct.ThrowIfCancellationRequested();return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1,"Synthetic independent Wang",root,true)]);}}
    sealed class Discard:IEditingDraftInteraction{public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview r,CancellationToken ct)=>Task.FromResult(EditingDraftChoice.Discard);}
    static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file));}
}

internal static class IndependentWang
{
    internal sealed record Score(int Checked,int Errors,int Red,int Green,int Blue,int TransparentKey);
    // Expectations/masks fixed before observing any product pixels. Native page64x96.
    internal static Score Compare(byte[] bgra,int width,int height){
        int count=0,errors=0,red=0,green=0,blue=0,key=0;
        for(int y=0;y<height;y++)for(int x=0;x<width;x++){
            double sx=(x+.5)*64/width,sy=(y+.5)*96/height;int b=96,g=96,r=96;
            bool left=sx>=20&&sx<=24,right=sx>=32&&sx<=36,top=sy>=26&&sy<=30,bottom=sy>=42&&sy<=46;
            if(left&&top){b=g=0;r=255;red++;}else if(right&&top){b=r=0;g=255;green++;}else if(right&&bottom){b=255;g=r=0;blue++;}else if(left&&bottom)key++;
            else if(sx>=13&&sx<=43&&sy>=17&&sy<=55)continue;
            int i=(y*width+x)*4;count++;if(Math.Abs(bgra[i]-b)>1||Math.Abs(bgra[i+1]-g)>1||Math.Abs(bgra[i+2]-r)>1||bgra[i+3]!=255)errors++;
        }return new(count,errors,red,green,blue,key);
    }
    internal static void Write(string path){
        byte[] tag=Tag();const int n=15,bits=194,dx=200,dy=208,mark=216;int pixels=(mark+tag.Length+3)&~3;
        using var file=new FileStream(path,FileMode.CreateNew);using var w=new BinaryWriter(file);w.Write((ushort)0x4949);w.Write((ushort)42);w.Write((uint)8);w.Write((ushort)n);
        void Entry(ushort t,ushort type,uint count,uint value){w.Write(t);w.Write(type);w.Write(count);w.Write(value);}
        Entry(256,4,1,64);Entry(257,4,1,96);Entry(258,3,3,bits);Entry(259,3,1,1);Entry(262,3,1,2);Entry(273,4,1,(uint)pixels);Entry(274,3,1,1);Entry(277,3,1,3);Entry(278,4,1,96);Entry(279,4,1,64*96*3);Entry(282,5,1,dx);Entry(283,5,1,dy);Entry(284,3,1,1);Entry(296,3,1,2);Entry(32932,1,(uint)tag.Length,mark);w.Write(0u);
        if(file.Position!=bits)throw new InvalidOperationException("IndependentIfdLayout");w.Write((ushort)8);w.Write((ushort)8);w.Write((ushort)8);w.Write(300u);w.Write(1u);w.Write(300u);w.Write(1u);w.Write(tag);while(file.Position<pixels)w.Write((byte)0);w.Write(Enumerable.Repeat((byte)96,64*96*3).ToArray());
    }
    static byte[] Tag(){
        using var m=new MemoryStream();using var w=new BinaryWriter(m,Encoding.ASCII,true);w.Write(196612);w.Write(1);w.Write(5);w.Write(164);
        byte[] attributes=new byte[164];int[] fields=[1,16,20,40,52];for(int i=0;i<fields.Length;i++)BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(i*4),fields[i]);BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(112),1700000000);BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(116),1);w.Write(attributes);
        byte[] rotation=new byte[36];int[] values=[1,1000,96,96,96,96,0,0,0x23456789];for(int i=0;i<values.Length;i++)BinaryPrimitives.WriteInt32LittleEndian(rotation.AsSpan(i*4),values[i]);Named("OiAnoDat",rotation);
        using var bitmap=new MemoryStream();using(var p=new BinaryWriter(bitmap,Encoding.ASCII,true)){p.Write(40);p.Write(4);p.Write(4);p.Write((ushort)1);p.Write((ushort)24);p.Write(0);p.Write(48);p.Write(3780);p.Write(3780);p.Write(0);p.Write(0);for(int y=3;y>=0;y--)for(int x=0;x<4;x++)p.Write((x<2,y<2) switch{(true,true)=>new byte[]{0,0,255},(false,true)=>[0,255,0],(true,false)=>[255,255,255],_=>[255,0,0]});}
        Named("OiDIB",bitmap.ToArray());Named("OiGroup",Encoding.ASCII.GetBytes("independent-b\0"));Named("OiIndex",Encoding.ASCII.GetBytes("1\0"));return m.ToArray();
        void Named(string name,byte[] payload){w.Write(6);w.Write(12);var label=new byte[8];Encoding.ASCII.GetBytes(name).CopyTo(label,0);w.Write(label);w.Write(payload.Length);w.Write(payload);}
    }
}
