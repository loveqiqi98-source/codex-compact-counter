using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace CompactCounter {
// Optional decoder already installed with 64-bit Git for Windows. Load only
// the fixed Program Files location. No PATH search, downloads or temp logs.
internal sealed class ArchiveUsage {
    [StructLayout(LayoutKind.Sequential)] struct Buffer {public IntPtr Data;public UIntPtr Size,Pos;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string name,IntPtr file,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
    static extern IntPtr GetProcAddress(IntPtr module,string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Create();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate UIntPtr Context(IntPtr ctx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate UIntPtr Decode(IntPtr ctx,ref Buffer output,ref Buffer input);
    static readonly IntPtr library=Load();
    static IntPtr Load(){
        if(!Environment.Is64BitProcess)return IntPtr.Zero;
        string dir=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if(!Path.IsPathRooted(dir))return IntPtr.Zero;
        string dll=Path.Combine(dir,@"Git\mingw64\bin\libzstd.dll");
        return File.Exists(dll)?LoadLibraryEx(dll,IntPtr.Zero,0x900):IntPtr.Zero;
    }
    static T Function<T>(string name) where T:class {
        var ptr=GetProcAddress(library,name);
        if(ptr==IntPtr.Zero)throw new IOException();
        return (T)(object)Marshal.GetDelegateForFunctionPointer(ptr,typeof(T));
    }
    readonly string cacheFile;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    Dictionary<string,long> cache=new Dictionary<string,long>();
    public bool Busy;
    public ArchiveUsage(string dir){
        if(dir==null)return;
        cacheFile=Path.Combine(dir,"periods.json");
        try{if(File.Exists(cacheFile))cache=json.Deserialize<Dictionary<string,long>>(File.ReadAllText(cacheFile))??cache;}
        catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
    }
    public long? Before(string path,DateTimeOffset cutoff){
        if(library==IntPtr.Zero||!File.Exists(path))return null;
        try{
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                string key=Engine.Identity(file)+"|"+file.Length+"|"+cutoff.ToUnixTimeSeconds();
                long value;
                if(cache.TryGetValue(key,out value))return value<0?(long?)null:value;
                if(Busy)return null;
                Busy=true; // At most one uncached archive per background pass.
                value=Scan(file,cutoff)??-1;
                cache[key]=value;
                if(cacheFile!=null){
                    Directory.CreateDirectory(Path.GetDirectoryName(cacheFile));
                    File.WriteAllText(cacheFile+".tmp",json.Serialize(cache));
                    if(File.Exists(cacheFile))File.Replace(cacheFile+".tmp",cacheFile,null);
                    else File.Move(cacheFile+".tmp",cacheFile);
                }
                return value<0?(long?)null:value;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    static long? Scan(Stream file,DateTimeOffset cutoff){
        var create=Function<Create>("ZSTD_createDStream");
        var release=Function<Context>("ZSTD_freeDStream");
        var init=Function<Context>("ZSTD_initDStream");
        var decode=Function<Decode>("ZSTD_decompressStream");
        var src=new byte[131072];var dst=new byte[131072];var line=new byte[16384];
        var pinIn=GCHandle.Alloc(src,GCHandleType.Pinned);var pinOut=GCHandle.Alloc(dst,GCHandleType.Pinned);
        IntPtr ctx=create();
        try{
            if(ctx==IntPtr.Zero||init(ctx).ToUInt64()>int.MaxValue)return null;
            long? last=null;int used=0,count;
            ulong result=1;
            while((count=file.Read(src,0,src.Length))>0){
                var input=new Buffer{Data=pinIn.AddrOfPinnedObject(),Size=(UIntPtr)count};
                while(input.Pos!=input.Size){
                    var output=new Buffer{Data=pinOut.AddrOfPinnedObject(),Size=(UIntPtr)dst.Length};
                    UIntPtr before=input.Pos;
                    result=decode(ctx,ref output,ref input).ToUInt64();
                    if(result>int.MaxValue || (before==input.Pos && output.Pos==UIntPtr.Zero))return null;
                    int size=(int)output.Pos;
                    for(int at=0;at<size;){
                        int nl=Array.IndexOf(dst,(byte)10,at,size-at);
                        int end=nl<0?size:nl+1;
                        if(used<line.Length){
                            int n=Math.Min(line.Length-used,end-at);
                            Array.Copy(dst,at,line,used,n);used+=n;
                        }
                        at=end;
                        if(nl<0)break;
                        if(used<line.Length){
                            var d=UsageLog.Sample(line,0,used);
                            DateTimeOffset time;long tokens;
                            if(d!=null && DateTimeOffset.TryParse(Projection.Get(d,"timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out time)){
                                if(time>=cutoff)return last;
                                if(long.TryParse(Projection.Get(d,"total_token_usage.total_tokens"),out tokens)&&tokens>=0)last=tokens;
                            }
                        }
                        used=0;
                    }
                }
            }
            return result==0?last:null;
        }finally{if(ctx!=IntPtr.Zero)release(ctx);pinIn.Free();pinOut.Free();}
    }
}
}
