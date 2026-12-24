using System;
using System.IO;
using System.Web.Script.Serialization;
using Forms=System.Windows.Forms;

namespace CompactCounter {
// Use the same weekly snapshot as the card. No new polling of Codex or network.
internal sealed class ReminderState {
    public bool Enabled=true;
    public long Deadline;
    public int Stage;

    public int Due(WeeklyLimit limit,DateTimeOffset now) {
        if(!Enabled || limit==null || !limit.Current(now))return 0;
        var left=limit.Reset-now;
        int stage=left<=TimeSpan.FromHours(1)?2:left<=TimeSpan.FromDays(1)?1:0;
        return Deadline==limit.Reset.ToUnixTimeSeconds() && Stage>=stage?0:stage;
    }
}

internal sealed class ResetReminder : IDisposable {
    readonly string path;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    ReminderState state=new ReminderState();
    Forms.NotifyIcon icon;
    DateTimeOffset hideAt;
    public bool Enabled {get{return state.Enabled;}}
    public ResetReminder(string directory) {
        path=Path.Combine(directory,"reminders.json");
        try{if(File.Exists(path))state=json.Deserialize<ReminderState>(File.ReadAllText(path))??state;}
        catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
    }
    void Save(){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path+".tmp",json.Serialize(state));
            if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public void Toggle(){
        state.Enabled=!state.Enabled;
        if(!state.Enabled)Dispose();
        Save();
    }
    public void Tick(WeeklyLimit limit,DateTimeOffset now){
        if(icon!=null && now>=hideAt)Dispose();
        int stage=state.Due(limit,now);
        if(stage==0)return;
        var left=limit.Reset-now;
        string text="周额度将于 "+limit.Reset.ToLocalTime().ToString("MM/dd HH:mm")+" 重置，当前剩余 "+(100-limit.Used).ToString("0.##")+"%。";
        string title=left<TimeSpan.FromMinutes(1)?"Codex 周额度即将重置":
            stage==2?"Codex 周额度将在 1 小时内重置":"Codex 周额度将在 24 小时内重置";
        try{
            if(icon==null)icon=new Forms.NotifyIcon{Icon=System.Drawing.SystemIcons.Information,Text="Codex 额度提醒",Visible=true};
            icon.ShowBalloonTip(10000,title,text,Forms.ToolTipIcon.Info);
            hideAt=now.AddSeconds(30);
        }catch(System.ComponentModel.Win32Exception){Dispose();return;}
        state.Deadline=limit.Reset.ToUnixTimeSeconds();state.Stage=stage;Save();
    }
    public void Dispose(){if(icon!=null){icon.Dispose();icon=null;}}
}
}
