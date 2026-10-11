using System.Numerics;

// A geometric reference policy, independent of production code. Product acceptance requires matching declared units.
internal static class GeometryReference
{
    internal static Matrix3x2 Build(float cropX,float cropY,float width,float height,bool flipX,bool flipY,int quarterTurns,float dpiX,float dpiY,float zoom,float offsetX,float offsetY,float scrollX,float scrollY)
    {
        if(new[]{cropX,cropY,width,height,dpiX,dpiY,zoom,offsetX,offsetY,scrollX,scrollY}.Any(x=>!float.IsFinite(x))||width<=0||height<=0||dpiX<=0||dpiY<=0||zoom<=0||quarterTurns is <0 or >3)throw new ArgumentException("Invalid analytical geometry");
        var transform=Matrix3x2.CreateTranslation(-cropX,-cropY)*Matrix3x2.CreateScale(flipX?-1:1,flipY?-1:1)*Matrix3x2.CreateTranslation(flipX?width:0,flipY?height:0);
        var rotation=quarterTurns switch{0=>Matrix3x2.Identity,1=>new Matrix3x2(0,1,-1,0,height,0),2=>new Matrix3x2(-1,0,0,-1,width,height),3=>new Matrix3x2(0,-1,1,0,0,width),_=>throw new ArgumentException()};
        float xDpi=quarterTurns%2==0?dpiX:dpiY,yDpi=quarterTurns%2==0?dpiY:dpiX;
        return transform*rotation*Matrix3x2.CreateScale(96/xDpi*zoom,96/yDpi*zoom)*Matrix3x2.CreateTranslation(offsetX-scrollX,offsetY-scrollY);
    }
    internal static void SelfTest(){
        var transform=Build(10,5,80,40,true,false,1,200,100,2,12,18,4,7);
        foreach(var pair in new[]{(new Vector2(10,5),new Vector2(84.8f,87.8f)),(new Vector2(90,45),new Vector2(8,11)),(new Vector2(50,25),new Vector2(46.4f,49.4f))})if(Vector2.Distance(Vector2.Transform(pair.Item1,transform),pair.Item2)>.0001f)throw new Exception("Independent known-coordinate fixture mismatch");
        foreach(int rotation in Enumerable.Range(0,4))foreach(bool fx in new[]{false,true})foreach(bool fy in new[]{false,true}){
            var matrix=Build(10,5,80,40,fx,fy,rotation,200,100,1.7f,12,18,4,7);if(!Matrix3x2.Invert(matrix,out var inverse))throw new Exception("Geometry not invertible");
            foreach(var point in new[]{new Vector2(10,5),new Vector2(90,45),new Vector2(50,25)})if(Vector2.Distance(Vector2.Transform(Vector2.Transform(point,matrix),inverse),point)>.0001f)throw new Exception("Source/view roundtrip mismatch");
        }
    }
}
