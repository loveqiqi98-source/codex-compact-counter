using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CompactCounter {
internal struct PeriodDates { public long Created,Updated; }

public sealed class WeeklyLimit {
    public DateTimeOffset Seen,Reset;
    public decimal Used;
    public DateTimeOffset Start {get{return Reset.AddDays(-7);}}
    public bool Current(DateTimeOffset now){return Seen<=now && Start<=Seen && now<Reset;}
    public static string Key(WeeklyLimit q){return q==null?"":q.Reset.UtcTicks+"|"+q.Seen.UtcTicks+"|"+q.Used;}
    public static WeeklyLimit Parse(Dictionary<string,string> d,DateTimeOffset time) {
        string id=Projection.Get(d,"limit_id");
        if(id!="" && id!="codex")return null;
        foreach(string path in new[]{"primary.","secondary."}){
            long reset;decimal used;
            if(Projection.Get(d,path+"window_minutes")!="10080" ||
               !long.TryParse(Projection.Get(d,path+"resets_at"),out reset) || reset<604800 || reset>253402300799L ||
               !decimal.TryParse(Projection.Get(d,path+"used_percent"),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out used)
               || used<0 || used>100)continue;
            var q=new WeeklyLimit{Reset=DateTimeOffset.FromUnixTimeSeconds(reset),Seen=time,Used=used};
            if(q.Current(time))return q;
        }
        return null;
    }
}

// Locate the cumulative sample just BEFORE a boundary. Never add snapshots
// from parallel chats or subtract an account percentage to estimate chat cost.
internal static class UsageLog {
    static readonly byte[] Marker=Encoding.ASCII.GetBytes("\"token_count\"");
    static readonly byte[] Prefix=Encoding.ASCII.GetBytes("{\"timestamp\":\"");
    static bool Contains(byte[] bytes,int from,int end,byte[] key){
        for(int i=from;i<=end-key.Length;i++){
            if(bytes[i]!=key[0])continue;
            int k=1;while(k<key.Length&&bytes[i+k]==key[k])k++;
            if(k==key.Length)return true;
        }
        return false;
    }
    static void ReadAt(Stream stream,long start,byte[] bytes,int count){
        stream.Position=start;int done=0;
        while(done<count){int n=stream.Read(bytes,done,count-done);if(n==0)throw new EndOfStreamException();done+=n;}
    }
    // Search by complete JSONL line, never convert message bytes into text.
    static long Near(Stream s,DateTimeOffset cutoff){
        long lo=0,hi=s.Length;
        byte[] buffer=new byte[65536];
        while(hi-lo>65536){
            long middle=lo+(hi-lo)/2,pos=middle;
            int next=-1;
            while(pos<s.Length){
                int count=(int)Math.Min(buffer.Length,s.Length-pos);
                ReadAt(s,pos,buffer,count);
                next=Array.IndexOf(buffer,(byte)10,0,count);
                if(next>=0){pos+=next+1;break;}
                pos+=count;
                if(pos-middle>128*1024*1024)throw new IOException();
            }
            if(pos>=s.Length){hi=middle;continue;}
            int size=(int)Math.Min(64,s.Length-pos);
            ReadAt(s,pos,buffer,size);
            if(!Contains(buffer,0,Math.Min(size,Prefix.Length),Prefix))throw new IOException();
            int end=Array.IndexOf(buffer,(byte)34,Prefix.Length,size-Prefix.Length);
            DateTimeOffset stamp;
            if(end<0||!DateTimeOffset.TryParse(Encoding.ASCII.GetString(buffer,Prefix.Length,end-Prefix.Length),
                CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out stamp))throw new IOException();
            if(stamp<cutoff)lo=pos;else hi=middle;
        }
        return Math.Min(s.Length,hi+65536);
    }
    public static FileStream Open(string path){
        return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.RandomAccess);
    }
    // Inspect only token_count metadata, newest complete line first.
    public static Dictionary<string,string> Sample(byte[] bytes,int line,int length){
        if(!Contains(bytes,line,line+Math.Min(length,256),Marker))return null;
        using(var input=new MemoryStream(bytes,line,length,false))
        using(var p=new Projection(input,0,length)){
            Dictionary<string,string>d;bool bad;
            if(p.Next(out d,out bad)&&!bad && Projection.Get(d,"type")=="event_msg" && Projection.Get(d,"p.type")=="token_count")return d;
        }
        return null;
    }
    static IEnumerable<Dictionary<string,string>> Samples(Stream s,long end,int budget){
        const int block=65536;
        long floor=Math.Max(0,end-budget);
        byte[] bytes=new byte[block+16384];
        while(end>floor){
            long start=Math.Max(floor,end-block);
            int n=(int)Math.Min(bytes.Length,s.Length-start);
            ReadAt(s,start,bytes,n);
            int at=(int)(end-start);
            while(at>0){
                int lf=Array.LastIndexOf(bytes,(byte)10,at-1,at);
                int line=lf+1;
                if(lf<0 && start!=0)break;
                at=Math.Max(0,lf);
                int stop=Array.IndexOf(bytes,(byte)10,line,n-line);
                if(stop<0)continue;
                var sample=Sample(bytes,line,stop+1-line);
                if(sample!=null)yield return sample;
            }
            end=start;
        }
    }
    static bool Time(Dictionary<string,string> d,out DateTimeOffset t){
        return DateTimeOffset.TryParse(Projection.Get(d,"timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out t);
    }
    public static WeeklyLimit Latest(Stream s,DateTimeOffset now){
        foreach(var d in Samples(s,s.Length,1024*1024)){
            DateTimeOffset t;if(!Time(d,out t))continue;
            var q=WeeklyLimit.Parse(d,t);
            if(q!=null && q.Current(now))return q;
        }
        return null;
    }
    public static long? Before(Stream s,DateTimeOffset cutoff) {
        long end=Near(s,cutoff);
        foreach(var d in Samples(s,end,4*1024*1024)){
            DateTimeOffset t;long total;
            if(Time(d,out t)&&t<cutoff && long.TryParse(Projection.Get(d,"total_token_usage.total_tokens"),out total) && total>=0)return total;
        }
        return null;
    }
}

public sealed class PeriodIndex {
    readonly string root;
    readonly Dictionary<string,long> baselines=new Dictionary<string,long>();
    readonly Dictionary<string,Stamp> latest=new Dictionary<string,Stamp>();
    sealed class Stamp {public long Length,Write;public WeeklyLimit Limit;}
    readonly ArchiveUsage archives;
    Dictionary<string,string> compressed;
    public PeriodIndex(string rootPath,string cacheDir=null){root=rootPath;archives=new ArchiveUsage(cacheDir);}
    public static DateTimeOffset MonthStart(DateTimeOffset now){
        var local=now.LocalDateTime;
        return new DateTimeOffset(new DateTime(local.Year,local.Month,1,0,0,0,DateTimeKind.Local));
    }
    static string FileId(string path){
        var name=Path.GetFileNameWithoutExtension(path);
        return name.Length>=36?Engine.ValidId(name.Substring(name.Length-36)):"";
    }
    WeeklyLimit Limits(IEnumerable<FileInfo> files,DateTimeOffset now){
        WeeklyLimit best=null;
        foreach(var f in files.OrderByDescending(x=>x.LastWriteTimeUtc)){
            if(f.LastWriteTimeUtc<now.AddDays(-7).UtcDateTime)break;
            if(best!=null && f.LastWriteTimeUtc<best.Seen.UtcDateTime.AddSeconds(-2))break;
            try{
                Stamp cached;
                if(!latest.TryGetValue(f.FullName,out cached)||cached.Length!=f.Length||cached.Write!=f.LastWriteTimeUtc.Ticks){
                    cached=new Stamp{Length=f.Length,Write=f.LastWriteTimeUtc.Ticks};
                    using(var stream=UsageLog.Open(f.FullName))cached.Limit=UsageLog.Latest(stream,now);
                    latest[f.FullName]=cached;
                }
                var q=cached.Limit;
                if(q!=null && q.Current(now) && (best==null||q.Seen>best.Seen))best=q;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return best;
    }
    long? Baseline(FileInfo f,DateTimeOffset start) {
        try {
            using(var stream=UsageLog.Open(f.FullName)){
                string key=Engine.Identity(stream)+"|"+start.ToUnixTimeSeconds();
                long known;if(baselines.TryGetValue(key,out known))return known;
                long? found=UsageLog.Before(stream,start);
                if(found.HasValue)baselines[key]=found.Value;
                return found;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    TokenUsage Period(TokenUsage all,Dictionary<string,FileInfo> files,DateTimeOffset start) {
        long from=start.ToUnixTimeSeconds();
        var values=new Dictionary<string,long>();int missing=0;
        foreach(var id in all.Ids) {
            PeriodDates d;long n=all.Raw(id);
            if(n==0){values[id]=0;continue;}
            if(!all.Dates.TryGetValue(id,out d)){missing++;continue;}
            if(d.Updated<from){values[id]=0;continue;}
            if(d.Created>=from){values[id]=n;continue;}
            FileInfo f;
            string archivePath;
            long? prior=files.TryGetValue(id,out f)?Baseline(f,start):
                compressed.TryGetValue(id,out archivePath)?archives.Before(archivePath,start):null;
            if(prior.HasValue && prior<=n)values[id]=n-prior.Value;
            else missing++;
        }
        return new TokenUsage(values){Missing=missing};
    }
    public void Populate(TokenUsage all,DateTimeOffset now){
        var unavailable=new TokenUsage("等待新的周额度记录");
        all.Week=unavailable;all.Month=new TokenUsage("周期数据暂不可用");

        try{
            archives.Busy=false;
            var allFiles=new DirectoryInfo(root).GetFiles("*.jsonl*",SearchOption.AllDirectories).ToList();
            var parent=Directory.GetParent(root);
            if(parent!=null && String.Equals(new DirectoryInfo(root).Name,"sessions",StringComparison.OrdinalIgnoreCase)){
                var archived=new DirectoryInfo(Path.Combine(parent.FullName,"archived_sessions"));
                if(archived.Exists)allFiles.AddRange(archived.GetFiles("*.jsonl*",SearchOption.AllDirectories));
            }
            compressed=new Dictionary<string,string>();
            foreach(var a in allFiles.Where(f=>f.Name.EndsWith(".jsonl.zst",StringComparison.OrdinalIgnoreCase)))
                compressed[FileId(Path.GetFileNameWithoutExtension(a.Name))]=a.FullName;
            var files=allFiles
                .Where(f=>f.Extension.Equals(".jsonl",StringComparison.OrdinalIgnoreCase)).ToArray();
            var byId=files.GroupBy(f=>FileId(f.FullName)).Where(g=>g.Key!="").ToDictionary(g=>g.Key,g=>g.OrderByDescending(f=>f.LastWriteTimeUtc).First());
            all.Limit=Limits(files,now);
            if(all.Status!=""){all.Week=all.Month=new TokenUsage(all.Status);return;}
            if(all.Limit!=null)all.Week=Period(all,byId,all.Limit.Start);
            all.Month=Period(all,byId,MonthStart(now));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
}
