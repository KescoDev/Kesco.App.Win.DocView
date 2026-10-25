/* Internal typed ABI v1. Variadic libtiff calls never cross the C# boundary.
   File sessions own a duplicated admitted handle; memory/writer callbacks stay bounded. */
#include "tiffio.h"
#include <stdint.h>
#include <stdlib.h>
#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <limits.h>
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#define API __declspec(dllexport)
#define LIMIT ((uint64_t)64 * 1024 * 1024)
typedef int64_t (*read_fn)(void*,void*,int64_t);
typedef int64_t (*write_fn)(void*,void*,int64_t);
typedef uint64_t (*seek_fn)(void*,uint64_t,int);
typedef int (*close_fn)(void*);
typedef uint64_t (*size_fn)(void*);
typedef struct dv_tiff {
 TIFF* tif;
 void* client;
 read_fn read;
 write_fn write;
 seek_fn seek;
 close_fn close;
 size_fn size;
 char error[1024];
 int invalid_directory_graph;
 int strict_decode;
 int strict_decode_diagnostic;
 HANDLE read_file;
} dv_tiff;
static tmsize_t read_bridge(thandle_t h,void* b,tmsize_t n) {
 dv_tiff* s=(dv_tiff*)h;
 if(s->read_file){DWORD received=0;if(n<0||(uint64_t)n>LIMIT||!ReadFile(s->read_file,b,(DWORD)n,&received,NULL))return -1;return (tmsize_t)received;}
 return (tmsize_t)s->read(s->client,b,n);
}
static tmsize_t write_bridge(thandle_t h,void* b,tmsize_t n) { dv_tiff* s=(dv_tiff*)h;return (tmsize_t)s->write(s->client,b,n); }
static toff_t seek_bridge(thandle_t h,toff_t o,int w) {
 dv_tiff* s=(dv_tiff*)h;
 if(s->read_file){LARGE_INTEGER distance,result;distance.QuadPart=(int64_t)o;if(w<0||w>2||!SetFilePointerEx(s->read_file,distance,&result,(DWORD)w))return (toff_t)-1;return (toff_t)result.QuadPart;}
 return s->seek(s->client,o,w);
}
static int close_bridge(thandle_t h) { dv_tiff* s=(dv_tiff*)h;if(s->read_file){CloseHandle(s->read_file);s->read_file=NULL;}return s->close(s->client); }
static toff_t size_bridge(thandle_t h) {
 dv_tiff* s=(dv_tiff*)h;
 if(s->read_file){LARGE_INTEGER size;if(!GetFileSizeEx(s->read_file,&size)||size.QuadPart<0)return 0;return (toff_t)size.QuadPart;}
 return s->size(s->client);
}
static int map_bridge(thandle_t h,void** b,toff_t* n) { (void)h;(void)b;(void)n;return 0; }
static void unmap_bridge(thandle_t h,void* b,toff_t n) { (void)h;(void)b;(void)n; }
static int error_bridge(TIFF* t,void* user,const char* module,const char* format,va_list args) {
 dv_tiff* s=(dv_tiff*)user;(void)t;(void)module;
 if(s->strict_decode)s->strict_decode_diagnostic=1;
 vsnprintf(s->error,sizeof(s->error),format,args);s->error[sizeof(s->error)-1]=0;return 1;
}
static int warning_bridge(TIFF* t,void* user,const char* module,const char* format,va_list args) {
 dv_tiff* s=(dv_tiff*)user;
 (void)t;(void)module;(void)args;
 if(s->strict_decode)s->strict_decode_diagnostic=1;
 /* libtiff 4.7.2 heals an IFD loop and reports it as a per-handle warning.
    DocView must reject the malformed graph instead of advertising a partial document. */
 if(strstr(format,"IFD loop"))s->invalid_directory_graph=1;
 return 1;
}
API int dv_abi(void) { return 1; }
API const char* dv_version(void) { return TIFFGetVersion(); }
API int dv_codec(int scheme) { return TIFFIsCODECConfigured((uint16_t)scheme); }
static dv_tiff* open_session(const char* mode,void* client,read_fn r,write_fn w,seek_fn k,close_fn c,size_fn z,HANDLE input_file) {
 dv_tiff* s=(dv_tiff*)calloc(1,sizeof(dv_tiff));
 TIFFOpenOptions* opt;
 if(!s)return NULL;
 s->client=client;s->read=r;s->write=w;s->seek=k;s->close=c;s->size=z;
 if(input_file&&!DuplicateHandle(GetCurrentProcess(),input_file,GetCurrentProcess(),&s->read_file,0,FALSE,DUPLICATE_SAME_ACCESS)){free(s);return NULL;}
 if(s->read_file){LARGE_INTEGER zero;zero.QuadPart=0;if(!SetFilePointerEx(s->read_file,zero,NULL,FILE_BEGIN)){CloseHandle(s->read_file);free(s);return NULL;}}
 opt=TIFFOpenOptionsAlloc();if(!opt){if(s->read_file)CloseHandle(s->read_file);free(s);return NULL;}
 TIFFOpenOptionsSetMaxSingleMemAlloc(opt,(tmsize_t)LIMIT);
 TIFFOpenOptionsSetMaxCumulatedMemAlloc(opt,(tmsize_t)(2*LIMIT));
 TIFFOpenOptionsSetErrorHandlerExtR(opt,error_bridge,s);
 TIFFOpenOptionsSetWarningHandlerExtR(opt,warning_bridge,s);
 s->tif=TIFFClientOpenExt("DocView-private-stream",mode,(thandle_t)s,read_bridge,write_bridge,seek_bridge,close_bridge,size_bridge,map_bridge,unmap_bridge,opt);
 TIFFOpenOptionsFree(opt);
 if(!s->tif){if(s->read_file)CloseHandle(s->read_file);free(s);return NULL;}
 return s;
}
API dv_tiff* dv_open(const char* mode,void* client,read_fn r,write_fn w,seek_fn k,close_fn c,size_fn z) { return open_session(mode,client,r,w,k,c,z,NULL); }
API dv_tiff* dv_open_file(HANDLE file,void* client,read_fn r,write_fn w,seek_fn k,close_fn c,size_fn z) { return open_session("r",client,r,w,k,c,z,file); }
API void dv_close(dv_tiff* s) { if(s){if(s->tif)TIFFClose(s->tif);free(s);} }
API const char* dv_error(dv_tiff* s) { return s?s->error:"TIFF_OPEN_FAILED"; }
API int dv_directory(dv_tiff* s,int index) { return index>=0&&index<=32767&&TIFFSetDirectory(s->tif,(tdir_t)index); }
API int dv_subdirectory(dv_tiff* s,int64_t offset) { return offset>=0&&TIFFSetSubDirectory(s->tif,(uint64_t)offset); }
API int64_t dv_offset(dv_tiff* s) { uint64_t n=TIFFCurrentDirOffset(s->tif);return n<=INT64_MAX?(int64_t)n:-1; }
API int dv_read_directory(dv_tiff* s) { return TIFFReadDirectory(s->tif); }
API int dv_count(dv_tiff* s) {
 tdir_t count;
 if(s->invalid_directory_graph)return -1;
 s->error[0]=0;
 /* Follow directory links with libtiff's bounded, loop-aware metadata API;
    do not decode every directory's complete tags merely to count pages. */
 count=TIFFNumberOfDirectories(s->tif);
 if(s->error[0]||s->invalid_directory_graph||count>32767)return -1;
 return (int)count;
}
API int dv_is_tiled(dv_tiff* s) { return TIFFIsTiled(s->tif); }
API int dv_is_msb(dv_tiff* s) { return TIFFIsMSB2LSB(s->tif); }
API int64_t dv_scanline(dv_tiff* s) { uint64_t n=TIFFScanlineSize64(s->tif);return n<=INT64_MAX?(int64_t)n:-1; }
API int64_t dv_tile_row(dv_tiff* s) { uint64_t n=TIFFTileRowSize64(s->tif);return n<=INT64_MAX?(int64_t)n:-1; }
API int64_t dv_tiles(dv_tiff* s) { return TIFFNumberOfTiles(s->tif); }
/* Preview recovery only: a zero offset cannot point to TIFF image data. libtiff may
   have already repaired a zero byte-count, so retain the missing-offset distinction. */
API int dv_missing_block(dv_tiff* s,int index) {
 uint32_t count=TIFFIsTiled(s->tif)?TIFFNumberOfTiles(s->tif):TIFFNumberOfStrips(s->tif);
 int error=0;
 uint64_t offset,bytes;
 if(index<0||(uint32_t)index>=count)return -1;
 offset=TIFFGetStrileOffsetWithErr(s->tif,(uint32_t)index,&error);if(error)return -1;
 bytes=TIFFGetStrileByteCountWithErr(s->tif,(uint32_t)index,&error);if(error)return -1;
 return offset==0||bytes==0;
}
API int dv_rgba_strip(dv_tiff* s,int row,uint32_t* pixels,int capacity) {
 uint32_t width=0,height=0,rows=0,n;
 TIFFGetField(s->tif,TIFFTAG_IMAGEWIDTH,&width);TIFFGetField(s->tif,TIFFTAG_IMAGELENGTH,&height);
 TIFFGetFieldDefaulted(s->tif,TIFFTAG_ROWSPERSTRIP,&rows);
 if(row<0||(uint32_t)row>=height||!rows||!width)return 0;
 n=rows<height-(uint32_t)row?rows:height-(uint32_t)row;
 if((uint64_t)n*width*4>LIMIT||(uint64_t)n*width>(uint64_t)capacity)return 0;
 return TIFFReadRGBAStripExt(s->tif,(uint32_t)row,pixels,1);
}
API int dv_rgba_tile(dv_tiff* s,int x,int y,uint32_t* pixels,int capacity) {
 uint32_t width=0,height=0;
 TIFFGetField(s->tif,TIFFTAG_TILEWIDTH,&width);TIFFGetField(s->tif,TIFFTAG_TILELENGTH,&height);
 if(x<0||y<0||!width||!height||(uint64_t)width*height*4>LIMIT||(uint64_t)width*height>(uint64_t)capacity)return 0;
 return TIFFReadRGBATileExt(s->tif,(uint32_t)x,(uint32_t)y,pixels,1);
}
API int64_t dv_read_encoded(dv_tiff* s,int tiled,int index,void* bytes,int count) {
 if(index<0||count<0||(uint64_t)count>LIMIT)return -1;
 return tiled?TIFFReadEncodedTile(s->tif,(uint32_t)index,bytes,count):TIFFReadEncodedStrip(s->tif,(uint32_t)index,bytes,count);
}
/* Additive ABI1 operation: strict output admission must not accept codec warning recovery.
   Ordinary preview/read operations retain their existing behavior. State belongs to one TIFF handle. */
API int64_t dv_read_encoded_strict(dv_tiff* s,int index,void* bytes,int count) {
 tmsize_t result;
 if(!s||index<0||count<0||(uint64_t)count>LIMIT)return -1;
 s->strict_decode_diagnostic=0;s->strict_decode=1;
 result=TIFFReadEncodedStrip(s->tif,(uint32_t)index,bytes,count);
 s->strict_decode=0;
 return s->strict_decode_diagnostic?-1:(int64_t)result;
}
API int64_t dv_write_tile(dv_tiff* s,int index,void* bytes,int count) {
 if(index<0||count<0||(uint64_t)count>LIMIT)return -1;
 return TIFFWriteEncodedTile(s->tif,(uint32_t)index,bytes,count);
}
API int dv_write_directory(dv_tiff* s) { return TIFFWriteDirectory(s->tif); }
API int64_t dv_read_raw_tile(dv_tiff* s,void* bytes,int capacity) {
 uint64_t size=TIFFGetStrileByteCount(s->tif,0);
 if(size>LIMIT||size>(uint64_t)capacity)return -1;
 return TIFFReadRawTile(s->tif,0,bytes,(tmsize_t)size);
}
API int dv_tile_range(dv_tiff* s,uint64_t* offset,uint64_t* count) {
 if(!TIFFFlushData(s->tif))return 0;
 *offset=TIFFGetStrileOffset(s->tif,0);*count=TIFFGetStrileByteCount(s->tif,0);
 return *count>0&&*count<=LIMIT;
}
static int short_tag(uint32_t tag) {
 switch(tag){case 258:case 259:case 262:case 274:case 277:case 284:case 296:case 339:case 290:return 1;default:return 0;}
}
static int long_tag(uint32_t tag) {
 switch(tag){case 254:case 256:case 257:case 278:case 322:case 323:return 1;default:return 0;}
}
API int dv_get_integer(dv_tiff* s,uint32_t tag,int defaulted,uint32_t* value) {
 if(short_tag(tag)){uint16_t v=0;int ok=defaulted?TIFFGetFieldDefaulted(s->tif,tag,&v):TIFFGetField(s->tif,tag,&v);*value=v;return ok;}
 if(long_tag(tag)){return defaulted?TIFFGetFieldDefaulted(s->tif,tag,value):TIFFGetField(s->tif,tag,value);}
 return 0;
}
API int dv_get_float(dv_tiff* s,uint32_t tag,double* value) {
 float v=0;int ok;if(tag!=282&&tag!=283)return 0;
 ok=TIFFGetField(s->tif,tag,&v);*value=v;return ok;
}
API int dv_get_pair(dv_tiff* s,uint32_t tag,uint16_t* a,uint16_t* b) { return tag==297?TIFFGetField(s->tif,tag,a,b):0; }
API int dv_get_colormap(dv_tiff* s,uint16_t* r,uint16_t* g,uint16_t* b,int capacity) {
 uint16_t bits=0,*rp=NULL,*gp=NULL,*bp=NULL;uint32_t n;
 TIFFGetFieldDefaulted(s->tif,TIFFTAG_BITSPERSAMPLE,&bits);
 if(bits>16)return 0;n=1u<<bits;
 if(n>(uint32_t)capacity||!TIFFGetField(s->tif,TIFFTAG_COLORMAP,&rp,&gp,&bp)||!rp||!gp||!bp)return 0;
 memcpy(r,rp,n*2);memcpy(g,gp,n*2);memcpy(b,bp,n*2);return (int)n;
}
API int dv_get_extras(dv_tiff* s,uint16_t* values,int capacity) {
 uint16_t n=0,*p=NULL;
 if(!TIFFGetField(s->tif,338,&n,&p))return -1;
 if(n>capacity||(!p&&n))return -2;
 memcpy(values,p,n*2);return n;
}
API int dv_get_text(dv_tiff* s,char* text,int capacity) {
 char* p=NULL;size_t n=0;if(capacity<=0||!TIFFGetField(s->tif,270,&p)||!p)return 0;
 while(n<(size_t)capacity-1&&p[n])n++;
 memcpy(text,p,n);text[n]=0;return (int)n+1;
}
API int dv_present(dv_tiff* s,uint32_t tag) {
 uint16_t *a=NULL,*b=NULL,*c=NULL;float* f=NULL;uint32_t n=0;void* p=NULL;
 switch(tag){
 case 291:case 342:return TIFFGetField(s->tif,tag,&a);
 case 301:return TIFFGetField(s->tif,tag,&a,&b,&c);
 case 318:case 319:return TIFFGetField(s->tif,tag,&f);
 case 34675:return TIFFGetField(s->tif,tag,&n,&p);
 default:return 0;}
}
API int dv_set_integer(dv_tiff* s,uint32_t tag,uint32_t value) {
 if(short_tag(tag))return value<=UINT16_MAX&&TIFFSetField(s->tif,tag,(int)value);
 if(long_tag(tag))return TIFFSetField(s->tif,tag,value);
 return 0;
}
API int dv_set_float(dv_tiff* s,uint32_t tag,double value) { return (tag==282||tag==283)&&TIFFSetField(s->tif,tag,value); }
API int dv_set_pair(dv_tiff* s,uint32_t tag,uint16_t a,uint16_t b) { return (tag==297||tag==530)&&TIFFSetField(s->tif,tag,(int)a,(int)b); }
API int dv_register_wang(dv_tiff* s) {
 static const TIFFFieldInfo field={32932,TIFF_VARIABLE2,TIFF_VARIABLE2,TIFF_BYTE,FIELD_CUSTOM,1,1,"OIAN_MARK_ATTRIBUTES"};
 return TIFFMergeFieldInfo(s->tif,&field,1)==0;
}
API int dv_set_wang(dv_tiff* s,const void* bytes,uint32_t count) { return count<=LIMIT&&TIFFSetField(s->tif,32932,count,bytes); }
API int dv_zip_quality(dv_tiff* s,int quality) { return quality>=1&&quality<=9&&TIFFSetField(s->tif,TIFFTAG_ZIPQUALITY,quality); }
