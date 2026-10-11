using System.Numerics;

// A geometric reference policy, independent of production code. Product acceptance requires matching declared units.
internal static class GeometryReference
{
    internal enum Mode{PixelPercent,FitWidth,FitHeight,FitPage,PhysicalSize}
    // Native source coordinates and the declared reference pixel grid are separate (PDF points are not pixels).
    // PhysicalSize requires measured screen density; no assumed 96-DPI monitor fallback.
    internal static Matrix3x2 ForMode(Mode mode,float cropX,float cropY,float width,float height,bool flipX,bool flipY,int turns,
        float? sourceUnitsPerInchX,float? sourceUnitsPerInchY,float pixelGridPerSourceX,float pixelGridPerSourceY,float percent,
        float viewportWidth,float viewportHeight,float pixelsPerDipX,float pixelsPerDipY,float? screenPpiX,float? screenPpiY)
    {
        if(!Enum.IsDefined(mode)||new[]{pixelGridPerSourceX,pixelGridPerSourceY,percent,viewportWidth,viewportHeight,pixelsPerDipX,pixelsPerDipY}.Any(v=>!float.IsFinite(v)||v<=0))throw new ArgumentException("Invalid declared display geometry");
        var native=Build(cropX,cropY,width,height,flipX,flipY,turns,96,96,1,0,0,0,0);
        float ow=turns%2==0?width:height,oh=turns%2==0?height:width;
        float gx=turns%2==0?pixelGridPerSourceX:pixelGridPerSourceY,gy=turns%2==0?pixelGridPerSourceY:pixelGridPerSourceX;
        if(mode==Mode.PhysicalSize){
            if(screenPpiX is not {} sx||screenPpiY is not {} sy||!float.IsFinite(sx)||!float.IsFinite(sy)||sx<=0||sy<=0)throw new NotSupportedException("Measured physical monitor density required");
            if(sourceUnitsPerInchX is not {} sourceX||sourceUnitsPerInchY is not {} sourceY||!float.IsFinite(sourceX)||!float.IsFinite(sourceY)||sourceX<=0||sourceY<=0)throw new NotSupportedException("Source physical density required");
            float ux=turns%2==0?sourceX:sourceY,uy=turns%2==0?sourceY:sourceX;
            return native*Matrix3x2.CreateScale(sx/ux/pixelsPerDipX,sy/uy/pixelsPerDipY);
        }
        float scale=mode switch{Mode.PixelPercent=>percent,Mode.FitWidth=>viewportWidth/(ow*gx),Mode.FitHeight=>viewportHeight/(oh*gy),Mode.FitPage=>Math.Min(viewportWidth/(ow*gx),viewportHeight/(oh*gy)),_=>throw new ArgumentException()};
        return native*Matrix3x2.CreateScale(gx*scale,gy*scale);
    }
    internal static Matrix3x2 Build(float cropX,float cropY,float width,float height,bool flipX,bool flipY,int quarterTurns,float dpiX,float dpiY,float zoom,float offsetX,float offsetY,float scrollX,float scrollY)
    {
        if(new[]{cropX,cropY,width,height,dpiX,dpiY,zoom,offsetX,offsetY,scrollX,scrollY}.Any(x=>!float.IsFinite(x))||width<=0||height<=0||dpiX<=0||dpiY<=0||zoom<=0||quarterTurns is <0 or >3)throw new ArgumentException("Invalid analytical geometry");
        var transform=Matrix3x2.CreateTranslation(-cropX,-cropY)*Matrix3x2.CreateScale(flipX?-1:1,flipY?-1:1)*Matrix3x2.CreateTranslation(flipX?width:0,flipY?height:0);
        var rotation=quarterTurns switch{0=>Matrix3x2.Identity,1=>new Matrix3x2(0,1,-1,0,height,0),2=>new Matrix3x2(-1,0,0,-1,width,height),3=>new Matrix3x2(0,-1,1,0,0,width),_=>throw new ArgumentException()};
        float xDpi=quarterTurns%2==0?dpiX:dpiY,yDpi=quarterTurns%2==0?dpiY:dpiX;
        return transform*rotation*Matrix3x2.CreateScale(96/xDpi*zoom,96/yDpi*zoom)*Matrix3x2.CreateTranslation(offsetX-scrollX,offsetY-scrollY);
    }
    internal static void SelfTest(){
        Matrix3x2 ModeMatrix(Mode mode,float? sx=null,float? sy=null)=>ForMode(mode,0,0,80,40,false,false,0,200,100,1,1,2,300,100,1.25f,1.5f,sx,sy);
        if(Vector2.Distance(Vector2.Transform(new Vector2(80,40),ModeMatrix(Mode.PixelPercent)),new Vector2(160,80))>.0001)throw new Exception("PixelPercent incorrectly applied source DPI");
        var unknownDensity=ForMode(Mode.PixelPercent,0,0,80,40,false,false,0,null,null,1,1,2,300,100,1.25f,1.5f,null,null);
        if(unknownDensity!=ModeMatrix(Mode.PixelPercent))throw new Exception("PixelPercent incorrectly required physical density");
        if(Vector2.Distance(Vector2.Transform(new Vector2(80,40),ModeMatrix(Mode.FitPage)),new Vector2(200,100))>.0001)throw new Exception("FitPage ignored bounding viewport");
        if(Vector2.Distance(Vector2.Transform(new Vector2(80,40),ModeMatrix(Mode.PhysicalSize,120,110)),new Vector2(38.4f,29.333333f))>.0001)throw new Exception("PhysicalSize units or anisotropic density mismatch");
        try{ModeMatrix(Mode.PhysicalSize);throw new Exception("Unknown physical density silently guessed");}catch(NotSupportedException){}
        var transform=Build(10,5,80,40,true,false,1,200,100,2,12,18,4,7);
        foreach(var pair in new[]{(new Vector2(10,5),new Vector2(84.8f,87.8f)),(new Vector2(90,45),new Vector2(8,11)),(new Vector2(50,25),new Vector2(46.4f,49.4f))})if(Vector2.Distance(Vector2.Transform(pair.Item1,transform),pair.Item2)>.0001f)throw new Exception("Independent known-coordinate fixture mismatch");
        foreach(int rotation in Enumerable.Range(0,4))foreach(bool fx in new[]{false,true})foreach(bool fy in new[]{false,true}){
            var matrix=Build(10,5,80,40,fx,fy,rotation,200,100,1.7f,12,18,4,7);if(!Matrix3x2.Invert(matrix,out var inverse))throw new Exception("Geometry not invertible");
            foreach(var point in new[]{new Vector2(10,5),new Vector2(90,45),new Vector2(50,25)})if(Vector2.Distance(Vector2.Transform(Vector2.Transform(point,matrix),inverse),point)>.0001f)throw new Exception("Source/view roundtrip mismatch");
        }
    }
}
