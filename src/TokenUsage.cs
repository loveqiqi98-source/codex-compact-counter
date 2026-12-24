using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CompactCounter {
// A fresh snapshot replaces the previous one. The database already contains
// cumulative totals, including archived chats, so never add successive reads.
public sealed class TokenUsage {
    readonly Dictionary<string,long> values;
    internal readonly Dictionary<string,PeriodDates> Dates=new Dictionary<string,PeriodDates>();
    public WeeklyLimit Limit;
    public TokenUsage Week,Month;
    public int Missing;
    public TokenUsage For(int period){return period==0?Week??this:period==1?Month??this:this;}
    internal long Raw(string id){return values[id];}
    public readonly decimal Total;
    public readonly string Status;
    public IEnumerable<string> Ids { get { return values.Keys; } }
    public int Count { get { return values.Count; } }

    public TokenUsage(string status) : this(new Dictionary<string,long>(),status) {}
    public TokenUsage(Dictionary<string,long> rows,string status="") {
        values=rows;
        Total=rows.Values.Sum(x=>(decimal)x);
        Status=status;
    }
    public bool Has(string id) { return values.ContainsKey(id); }
    public bool SameRows(TokenUsage other) {
        if(WeeklyLimit.Key(Limit)!=WeeklyLimit.Key(other.Limit) || Missing!=other.Missing)return false;
        if((Week==null)!=(other.Week==null)||(Month==null)!=(other.Month==null))return false;
        if(Week!=null&&!Week.SameRows(other.Week) || Month!=null&&!Month.SameRows(other.Month))return false;
        if(Status!=other.Status || Total!=other.Total || Count!=other.Count)return false;
        foreach(var row in values) {
            long n;
            if(!other.values.TryGetValue(row.Key,out n) || n!=row.Value)return false;
        }
        return true;
    }
    public static string Format(decimal n) {
        if(n>=100000000)return (n/100000000).ToString("0.##",CultureInfo.InvariantCulture)+" 亿";
        if(n>=10000)return (n/10000).ToString("0.##",CultureInfo.InvariantCulture)+" 万";
        return Exact(n);
    }
    static string Exact(decimal n) {return n.ToString("N0",CultureInfo.InvariantCulture);}
    public string Short(string id) {
        if(Status!="")return "—";
        if(id==null)return (Missing>0?"≥ ":"")+Format(Total);
        long n;return values.TryGetValue(id,out n)?Format(n):"—";
    }
    public decimal? Percent(string id) {
        long n;
        if(Status!="" || Total==0 || id==null || !values.TryGetValue(id,out n))return null;
        return n*100m/Total;
    }
    public string Share(string id) {
        decimal? percent=Percent(id);
        if(!percent.HasValue)return "";
        decimal share=percent.Value;
        return (share>0 && share<0.01m?"<0.01":share.ToString("0.##",CultureInfo.InvariantCulture))+"%";
    }
    public string Detail(string id) {
        if(Status!="")return Status;
        if(id==null)return Missing>0?"已统计 "+Exact(Total)+" Token，缺 "+Missing+" 个会话":"本机全部 "+Exact(Total)+" Token（含归档）";
        long n;
        if(!values.TryGetValue(id,out n))return id==""?"当前聊天尚未识别":"暂无本地用量记录";
        string text=Exact(n)+" Token";
        if(Total==0)return text;
        return text+(Missing>0?"  ·  占已统计用量 ":"  ·  占全部 ")+Share(id);
    }
}

public static class TokenIndex {
    const string Lib="winsqlite3.dll";
    const int ReadOnly=1, Row=100, Done=101, Integer=1;
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int size,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int index);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_type(IntPtr stmt,int index);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern long sqlite3_column_int64(IntPtr stmt,int index);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    static byte[] Utf8(string s){return Encoding.UTF8.GetBytes(s+"\0");}

    public static TokenUsage Read(string home) {
        try {
            var files=Directory.GetFiles(home,"state_*.sqlite")
                .Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^state_[0-9]+\.sqlite$"))
                .OrderByDescending(p=>Path.GetFileName(p).Length).ThenByDescending(p=>p,StringComparer.Ordinal);
            string path=files.FirstOrDefault();
            if(path==null)return new TokenUsage("未找到本机用量索引");
            return Query(path);
        } catch(IOException){} catch(UnauthorizedAccessException){} catch(DllNotFoundException){} catch(EntryPointNotFoundException){}
        return new TokenUsage("用量暂不可用，稍后自动重试");
    }

    static TokenUsage Query(string path) {
        IntPtr db=IntPtr.Zero,stmt=IntPtr.Zero;
        try {
            if(sqlite3_open_v2(Utf8(path),out db,ReadOnly,IntPtr.Zero)!=0)throw new IOException();
            bool dated=sqlite3_prepare_v2(db,Utf8("SELECT id,tokens_used,created_at,updated_at FROM threads"),-1,out stmt,IntPtr.Zero)==0;
            if(!dated && sqlite3_prepare_v2(db,Utf8("SELECT id, tokens_used FROM threads"),-1,out stmt,IntPtr.Zero)!=0)throw new IOException();
            var rows=new Dictionary<string,long>();
            var dates=new Dictionary<string,PeriodDates>();
            int result;
            while((result=sqlite3_step(stmt))==Row) {
                if(sqlite3_column_type(stmt,1)!=Integer)continue;
                string id=Engine.ValidId(Marshal.PtrToStringUni(sqlite3_column_text16(stmt,0)));
                long n=sqlite3_column_int64(stmt,1);
                if(id=="" || n<0)continue;
                rows[id]=n;
                if(dated && sqlite3_column_type(stmt,2)==Integer && sqlite3_column_type(stmt,3)==Integer)
                    dates[id]=new PeriodDates{Created=sqlite3_column_int64(stmt,2),Updated=sqlite3_column_int64(stmt,3)};
            }
            if(result!=Done)throw new IOException(); // Never publish a partial scan.
            var resultUsage=new TokenUsage(rows);
            foreach(var row in dates)resultUsage.Dates[row.Key]=row.Value;
            return resultUsage;
        } finally {
            if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);
            if(db!=IntPtr.Zero)sqlite3_close(db);
        }
    }
}
}
