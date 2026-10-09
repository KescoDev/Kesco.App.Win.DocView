#requires -Version 5.1
<# Read-only PE export verification for the self-contained singlefilehost (static CoreCLR).
   Upstream: dotnet/runtime v10.0.12 src/native/corehost/apphost/static/{CMakeLists.txt,singlefilehost.def}.
   A self-contained superhost has no separately loaded coreclr.dll; its pinned main image exports the documented runtime/debugger descriptors.
   No native LoadLibrary, injected code, target memory read or remote process mutation. #>
if(-not ('DocViewB20.SingleFileImage' -as [type])){
Add-Type @'
using System;
using System.IO;
using System.Text;
namespace DocViewB20 {
public static class SingleFileImage {
    static long Offset(uint rva, uint[,] sections, long length) {
        for(int i=0;i<sections.GetLength(0);i++) {
            uint start=sections[i,0],size=sections[i,1];
            if(rva>=start && (long)rva-start<size) {
                long result=sections[i,2]+((long)rva-start);
                if(result>=0 && result<length)return result;
            }
        }
        throw new InvalidDataException("PE_RVA_OUTSIDE_FILE");
    }
    public static bool HasCoreClr(string path) {
        using(var stream=File.OpenRead(path)) using(var reader=new BinaryReader(stream)) {
            if(reader.ReadUInt16()!=0x5a4d)return false;
            stream.Position=0x3c;int pe=reader.ReadInt32();
            if(pe<64 || pe>stream.Length-264)return false;
            stream.Position=pe;if(reader.ReadUInt32()!=0x4550 || reader.ReadUInt16()!=0x8664)return false;
            int count=reader.ReadUInt16();if(count<1 || count>96)return false;
            stream.Position=pe+20;int optional=reader.ReadUInt16();
            stream.Position=pe+24;if(reader.ReadUInt16()!=0x20b || optional<120)return false;
            stream.Position=pe+24+112;uint exports=reader.ReadUInt32();
            if(exports==0)return false;
            var sections=new uint[count,3];
            for(int i=0;i<count;i++) {
                stream.Position=pe+24+optional+i*40+12;
                sections[i,0]=reader.ReadUInt32();sections[i,1]=reader.ReadUInt32();sections[i,2]=reader.ReadUInt32();
            }
            long directory=Offset(exports,sections,stream.Length);
            stream.Position=directory+24;uint names=reader.ReadUInt32();
            reader.ReadUInt32();uint table=reader.ReadUInt32();
            if(names>65536)return false;
            long entries=Offset(table,sections,stream.Length);
            bool info=false,metrics=false,dac=false;
            for(uint i=0;i<names;i++) {
                stream.Position=entries+i*4;uint address=reader.ReadUInt32();
                stream.Position=Offset(address,sections,stream.Length);
                var name=new StringBuilder();bool terminated=false;
                for(int j=0;j<128;j++){byte ch=reader.ReadByte();if(ch==0){terminated=true;break;}name.Append((char)ch);}
                if(terminated){string value=name.ToString();info|=value=="DotNetRuntimeInfo";metrics|=value=="g_CLREngineMetrics";dac|=value=="g_dacTable";}
            }
            return info && metrics && dac;
        }
    }
}}
'@
}
