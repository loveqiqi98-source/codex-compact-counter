using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using CompactCounter;
class Tests {
 static string a="11111111-1111-4111-8111-111111111111",b="22222222-2222-4222-8222-222222222222";
 static int checks;
 static void Check(bool value,string name){if(!value)throw new Exception("FAIL "+name);Console.WriteLine("PASS "+name);checks++;}
 static string Meta(string id){return "{\"timestamp\":\"2026-11-16T00:00:00Z\",\"type\":\"session_meta\",\"payload\":{\"id\":\""+id+"\",\"cli_version\":\"test\",\"instructions\":\"PRIVATE_BODY_SENTINEL\"}}\n";}
 static string Event(int sec,string kind="compacted"){return "{\"timestamp\":\"2026-11-16T00:00:"+sec.ToString("00")+"Z\",\"type\":\""+kind+"\",\"payload\":{\"message\":\"PRIVATE_BODY_SENTINEL\"}}\n";}
 static void Write(string p,string s){File.WriteAllText(p,s,new UTF8Encoding(false));}
 static void Append(string p,string s){File.AppendAllText(p,s,new UTF8Encoding(false));}
 [STAThread]static int Main(string[] args){
  try {
   string home=Path.GetFullPath(args[0]);Directory.CreateDirectory(home);string logs=Path.Combine(home,"logs");Directory.CreateDirectory(logs);
   string state=Path.Combine(home,"data","state.json"),fa=Path.Combine(logs,"rollout-"+a+".jsonl"),fb=Path.Combine(logs,"rollout-"+b+".jsonl");
   Write(fa,Meta(a)+Event(1));var e=new Engine(logs,state);e.Poll();Check(e.Count(a)==1,"initial compacted marker");
   long bytes=e.BytesRead;e.Poll();Check(e.BytesRead==bytes,"unchanged files not rescanned");
   Append(fa,Event(1)+Event(2));e.Poll();Check(e.Count(a)==2,"append and duplicate deduplication");
   string partial=Event(3);Append(fa,partial.Substring(0,partial.Length-2));e.Poll();Check(e.Count(a)==2,"partial line deferred");
   e=new Engine(logs,state);e.Poll();Check(e.Count(a)==2,"restart during partial append");Append(fa,partial.Substring(partial.Length-2));e.Poll();Check(e.Count(a)==3,"partial line completed exactly once");
   Write(fb,Meta(b)+Event(1)+Event(4));e.Poll();Check(e.Count(b)==2&&e.Count(a)==3,"parallel sessions isolated");
   e=new Engine(logs,state);e.Poll();Check(e.Count(a)==3&&e.Count(b)==2,"restart persists counts and cursors");
   File.Move(fa,fa+".1");Write(fa,Meta(a)+Event(5));e.Poll();Check(e.Count(a)==4,"rename rotation and new file");
   File.Copy(fa+".1",Path.Combine(logs,"copy.jsonl"));e.Poll();Check(e.Count(a)==4,"copied log replay deduplicated");
   Write(fa,Meta(a)+Event(6));e.Poll();Check(e.Count(a)==5,"same-size rewrite detected by checkpoint hash");
   Write(fa,Meta(a));e.Poll();Append(fa,Event(7));e.Poll();Check(e.Count(a)==6,"truncate and append retains history");
   File.Move(fa,fa+".2");Write(fa,Event(8));e.Poll();Check(e.Count(a)==7,"headerless rotation associates filename UUID");
   Append(fa,"{\"timestamp\":\"2026-11-16T00:00:09Z\",\"type\":\"response_item\",\"payload\":{\"type\":\"compaction\",\"encrypted_content\":\"PRIVATE_BODY_SENTINEL\"}}\n");
   Append(fa,"{\"timestamp\":\"2026-11-16T00:00:10Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"context_compacted\"}}\n");e.Poll();Check(e.Count(a)==7&&e.Data.Events.Count(x=>x.Kind=="context_record")==1&&e.Data.Events.Count(x=>x.Kind=="notice")==1,"noncanonical markers kept separately without double count");
   Append(fa,"{\"timestamp\":\"2026-11-16T00:00:11Z\",\"type\":\"response_item\",\"payload\":{\"type\":\"message\",\"content\":[{\"text\":\"中文 PRIVATE_BODY_SENTINEL \\\"type\\\":\\\"compacted\\\"\"}]}}\n");e.Poll();Check(e.Count(a)==7,"body mentions cannot produce false events");
   Append(fa,"not-json\n"+Event(12));e.Poll();Check(e.Count(a)==8&&e.Data.Files.Values.Sum(x=>x.Invalid)==1,"malformed line reported and next line processed");
   Check(!File.ReadAllText(state).Contains("PRIVATE_BODY_SENTINEL"),"no chat content persisted");
   long offset=e.Data.Files.Values.Single(x=>x.Path==fa).Offset;Check(offset==new FileInfo(fa).Length,"UTF-8 byte checkpoint exact");
   // Unknown nested fields / escaped quotation marks are skipped structurally.
   Append(fa,"{\"payload\":{\"arbitrary\":[{\"nested\":[1,true,null,\"a\\\"b\"]}]},\"type\":\"compacted\",\"timestamp\":\"2026-11-16T00:00:13Z\"}\n");e.Poll();Check(e.Count(a)==9,"reordered metadata and nested bodies");
   // A source removed after discovery must not erase its persistent history.
   File.Move(fb,Path.Combine(home,"removed.jsonl"));e.Poll();Check(e.Count(b)==2,"removed source preserves indexed history");
   // Backup recovery replays unseen records, then deduplicates existing ones.
   Write(state,"broken");e=new Engine(logs,state);Check(e.Warning.Contains("备份"),"corrupted state falls back to atomic backup");e.Poll();Check(e.Count(a)==9&&e.Count(b)==2,"backup recovery reconciles events");
   Write(fa+".zst","compressed-binary\nnot-json\n");int badBefore=e.Data.Files.Values.Sum(x=>x.Invalid);e.Poll();Check(e.Data.Files.Values.Sum(x=>x.Invalid)==badBefore&&!e.Data.Files.Values.Any(x=>x.Path.EndsWith(".zst")),"compressed archives are not parsed as JSONL");
   e.Data.Files["legacy-zst"]=new Cursor{Path=fa+".zst",Session="33333333-3333-4333-8333-333333333333",Invalid=100000};e.Data.Sessions["33333333-3333-4333-8333-333333333333"]=new SessionInfo{Id="33333333-3333-4333-8333-333333333333"};e.Save();
   e=new Engine(logs,state);Check(!e.Data.Files.ContainsKey("legacy-zst")&&!e.Data.Sessions.ContainsKey("33333333-3333-4333-8333-333333333333")&&e.Count(a)==9,"legacy archive warnings migrated without losing counts");
   string index=Path.Combine(home,"session_index.jsonl");Write(index,"{\"id\":\""+a+"\",\"thread_name\":\"旧标题\"}\n{\"id\":\""+a+"\",\"thread_name\":\"测试聊天\"}\n");var titles=new TitleIndex(index);titles.Refresh();
   Check(titles.Resolve("测试聊天").SequenceEqual(new string[]{a})&&titles.Resolve("旧标题").Length==0,"sidebar title maps latest rename to exact session ID");
   Append(index,"{\"id\":\""+b+"\",\"thread_name\":\"测试聊天\"}\n");titles.Refresh();Check(titles.Resolve("测试聊天").Length==2,"duplicate titles remain ambiguous, never guess");
   Check(titles.Resolve("不存在").Length==0,"unmapped pages never reuse previous session");
   Check(Engine.IsPlainLog(fa+".1")&&Engine.IsPlainLog(fa+".old")&&!Engine.IsPlainLog(fa+".zip")&&!Engine.IsPlainLog(fa+".gz"),"rotation whitelist excludes compressed formats");
   var life=new LifecycleDecision();Check(!life.ShouldShow(false,false),"no counter before Codex opens");
   Check(life.ShouldShow(true,false),"opening Codex starts counter");
   Check(!life.ShouldShow(true,true),"existing counter never duplicated");
   life.UserClosed();Check(!life.ShouldShow(true,false),"manual hide respected until next Codex opening");
   Check(!life.ShouldShow(false,false)&&life.ShouldShow(true,false),"Codex close and reopen resets lifecycle");
   var owner=new Rectangle(300,200,800,600);var size=new Size(230,98);var area=new Rectangle(-1920,0,5760,2160);
   var dock=DockPlacement.Default(owner,size,area);var initial=dock.Position(owner,size,area);
   Check(initial==new Point(1108,272),"default dock sits next to Codex");
   Check(dock.Position(new Rectangle(340,225,800,600),size,area)==new Point(1148,297),"moving Codex preserves relative offset");
   Check(dock.Position(new Rectangle(300,200,1000,600),size,area)==new Point(1308,272),"resizing Codex keeps right edge attachment");
   dock=DockPlacement.Capture(owner,new Rectangle(1115,350,230,98),24);Check(dock.Position(owner,size,area)==new Point(1108,350),"drag release snaps to nearby right edge");
   dock=DockPlacement.Capture(owner,new Rectangle(40,360,230,98),24);Check(dock.Position(owner,size,area)==new Point(62,360),"drag release snaps to left edge");
   dock=DockPlacement.Capture(owner,new Rectangle(600,450,230,98),24);Check(dock.Position(new Rectangle(350,240,800,600),size,area)==new Point(650,490),"freely dragged position follows without jumping to default");
   string dockPath=Path.Combine(home,"window.json");dock.Save(dockPath);var restored=DockPlacement.Load(dockPath);Check(restored.Position(owner,size,area)==new Point(600,450),"dragged position survives restart");
   dock=new DockPlacement();var preferred=dock.Position(owner,size,area);dock.Position(owner,size,new Rectangle(0,0,1000,700));Check(dock.Position(owner,size,area)==preferred,"screen clamping does not overwrite preferred attachment");
   Check(dock.Position(new Rectangle(-1600,100,800,600),size,area)==new Point(-792,172),"negative monitor coordinates remain valid");
   UsageChecks.Run(home,a,b,Check);
   PeriodChecks.Run(home,a,b,Check);
   UiChecks.Run(home,Check);
   Console.WriteLine("ALL "+checks+" CHECKS PASSED");return 0;
  }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
 }
}

static class UiChecks {
 static void CheckPromos(LiteWindow card,string directory,Action<bool,string> check){
  Directory.CreateDirectory(directory);
  var now=new DateTimeOffset(2026,11,16,10,0,0,TimeSpan.FromHours(8));
  var bank=Path.Combine(directory,"promo-banked.json");
  var auto=Path.Combine(directory,"promo-automatic.json");
  string sample="{\"kind\":\"banked\",\"source\":\"https://x.com/thsottiaux/status/123\",\"summary\":\"示例 · 发放时间待定\",\"published\":\"2026-11-16T01:00:00Z\",\"expires\":\"2026-11-16T11:00:00+08:00\"}";
  card.RefreshPromos(now);
  check(card.Height==314,"weekly schedule alone never creates a promotion");
  File.WriteAllText(bank,sample);
  card.RefreshPromos(now);card.UpdateLayout();
  var title=Children<System.Windows.Controls.TextBlock>(card).Single(t=>t.Text=="Tibo · 赠送重置卡");
  check(title.IsVisible&&card.Height==390&&Children<System.Windows.Controls.Button>(card).Any(b=>b.Content.ToString()=="原文 ↗"),"Tibo banked announcement and source on the live card");
  card.RefreshPromos(now.AddSeconds(5));
  check(title.IsVisible&&Children<System.Windows.Controls.TextBlock>(card).Count(t=>t.Text==title.Text)==1,"same announcement stays mounted once");
  File.WriteAllText(auto,sample.Replace("banked","automatic").Replace("thsottiaux/status/123","OpenAI/status/456").Replace("11:00:00","12:00:00"));
  card.RefreshPromos(now);card.UpdateLayout();
  check(card.Height==466&&Children<System.Windows.Controls.TextBlock>(card).Any(t=>t.Text=="OpenAI · 临时额度重置"&&t.IsVisible),"automatic and saved resets coexist");
  card.RefreshPromos(now.AddHours(1));card.UpdateLayout();
  check(card.Height==390&&!title.IsVisible,"expiration removes just the ended item");
  card.RefreshPromos(now.AddHours(2));
  check(card.Height==314,"last expiration restores compact size");
  File.Delete(auto);
  foreach(string bad in new[]{sample.Replace("x.com","x.com.invalid"),sample.Replace("thsottiaux","unknown"),sample.Replace("https:","file:"),sample.Replace("+08:00",""),sample.Replace("01:00:00Z","04:00:00Z"),sample.Replace("banked","automatic"),sample.Replace("11-16T11","12-31T11"),"{",new string('x',4097)}){
   File.WriteAllText(bank,bad);
   if(PromoNotice.Read(directory,"banked",now)!=null)throw new Exception("Invalid promo accepted");
  }
  check(true,"ignore invalid, oversized, future, mismatched or untrusted notices");
  File.WriteAllText(bank,sample.Replace("x.com/thsottiaux/status/123","developers.openai.com/codex/changelog/#example").Replace("banked","automatic"));
  File.Move(bank,auto);
  card.RefreshPromos(now);
  check(card.Height==390,"OpenAI changelog source supported");
  File.Delete(auto);card.RefreshPromos(now);
  check(card.Height==314,"retraction collapses card without restarting");
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int message,IntPtr w,IntPtr l);
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr h,int index);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint command);
 static System.Collections.Generic.IEnumerable<T> Children<T>(System.Windows.DependencyObject node)where T:System.Windows.DependencyObject{for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);i++){var child=System.Windows.Media.VisualTreeHelper.GetChild(node,i);if(child is T)yield return (T)child;foreach(var sub in Children<T>(child))yield return sub;}}
 public static void Run(string home,Action<bool,string> check){
  var owner=new CompactCounter.SurfaceWindow(300,200);owner.Show();
  var card=new CompactCounter.LiteWindow(new CompactCounter.Engine(Path.Combine(home,"ui-logs"),Path.Combine(home,"ui-data","state.json")),true);card.SetPreview("示例聊天",3);card.Show();card.UpdateLayout();
  CheckPromos(card,Path.Combine(home,"ui-data"),check);
  var previewUsage=new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"preview",125000},{"other",375000}});
  card.SetPreview("示例聊天",3,previewUsage);
  var labels=Children<System.Windows.Controls.TextBlock>(card).Select(t=>t.Text).ToArray();
  check(labels.Contains("12.5 万")&&labels.Contains("50 万")&&labels.Contains("25%"),"card displays current usage, total and share");
  card.UpdateLayout();
  var meter=Children<System.Windows.Controls.ProgressBar>(card).Single(b=>b.IsVisible);
  var fill=(System.Windows.FrameworkElement)meter.Template.FindName("PART_Indicator",meter);
  check(meter.IsVisible && meter.Value==25 && Math.Abs(fill.ActualWidth-meter.ActualWidth/4)<1,"card fills one quarter of the displayed track at 25 percent");
  card.SetPreview("示例聊天",3,new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"preview",1},{"other",99999}}));
  card.UpdateLayout();
  check(Math.Abs(meter.Value-0.001)<0.000001 && fill.IsVisible && fill.ActualWidth>=2,"tiny nonzero share remains visible without rounding the actual percentage");
  card.SetPreview("示例聊天",3,new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"preview",0},{"other",100}}));
  card.UpdateLayout();
  check(meter.IsVisible && meter.Value==0 && !fill.IsVisible,"zero share shows an empty track");
  card.SetPreview("示例聊天",3,new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"preview",100}}));
  card.UpdateLayout();
  check(meter.Value==100 && fill.IsVisible && Math.Abs(fill.ActualWidth-meter.ActualWidth)<1,"single chat fills entire track");
  card.SetPreview("示例聊天",3,new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"other",530000}}));
  check(!meter.IsVisible && meter.Value==0,"unknown chat clears and hides the previous progress bar");
  labels=Children<System.Windows.Controls.TextBlock>(card).Select(t=>t.Text).ToArray();
  check(labels.Contains("—")&&labels.Contains("53 万")&&!labels.Contains("25%"),"missing chat clears old usage without hiding overall total");
  var allUsage=new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"preview",2000},{"other",2000}});
  allUsage.Limit=new WeeklyLimit{Used=39,Seen=DateTimeOffset.Now.AddMinutes(-1),Reset=DateTimeOffset.Now.AddDays(4)};
  allUsage.Week=previewUsage;
  allUsage.Month=new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"preview",310},{"other",690}});
  card.SetPreview("示例聊天",3,allUsage);card.UpdateLayout();
  var quota=Children<System.Windows.Controls.ProgressBar>(card).Single(b=>b!=meter);
  var panel=Children<QuotaPanel>(card).Single();
  var cutoff=allUsage.Limit.Reset;
  var alarm=new ReminderState();
  var cycle=new WeeklyLimit{Reset=cutoff,Seen=cutoff.AddDays(-6),Used=80};
  check(alarm.Due(cycle,cutoff.AddHours(-25))==0&&alarm.Due(cycle,cutoff.AddHours(-24))==1,"weekly notice begins at 24 hours");
  alarm.Deadline=cutoff.ToUnixTimeSeconds();alarm.Stage=1;
  check(alarm.Due(cycle,cutoff.AddHours(-4))==0&&alarm.Due(cycle,cutoff.AddHours(-1))==2,"one hour reminder follows once after day reminder");
  alarm.Stage=2;
  var persisted=new System.Web.Script.Serialization.JavaScriptSerializer();
  alarm=persisted.Deserialize<ReminderState>(persisted.Serialize(alarm));
  check(alarm.Due(cycle,cutoff.AddMinutes(-3))==0&&alarm.Due(cycle,cutoff)==0,"restarting and reaching expiry do not replay alerts");
  var later=new WeeklyLimit{Reset=cutoff.AddDays(7),Seen=cutoff.AddHours(2)};
  check(alarm.Due(later,later.Reset.AddMinutes(-5))==2,"new cycle after sleep emits only the most urgent reminder");
  alarm.Enabled=false;
  check(alarm.Due(later,later.Reset.AddMinutes(-5))==0,"disabled alerts remain silent");
  using(var options=new ResetReminder(home)){options.Toggle();}
  using(var options=new ResetReminder(home)){check(!options.Enabled,"reminder preference survives restart");}

  var expectedTime=cutoff.ToLocalTime().ToString("MM/dd HH:mm");
  Func<string,bool> shown=text=>Children<System.Windows.Controls.TextBlock>(panel).Any(t=>t.Text==text);
  var fixedQuota=new WeeklyLimit{Used=39,Seen=cutoff.AddDays(-7),Reset=cutoff};
  panel.Update(fixedQuota,cutoff.AddDays(-6).AddHours(-4));
  check(shown("6 天 4 小时后重置")&&shown(expectedTime),"countdown and exact local deadline are both visible");
  panel.Update(fixedQuota,cutoff.AddHours(-23).AddMinutes(-12));
  check(shown("23 小时 12 分钟后重置"),"same usage snapshot counts down below one day");
  panel.Update(fixedQuota,cutoff.AddMinutes(-7));
  check(shown("7 分钟后重置"),"last hour counts down in minutes");
  panel.Update(fixedQuota,cutoff.AddSeconds(-15));
  check(shown("不到 1 分钟后重置"),"last seconds do not display zero minutes");
  panel.Update(fixedQuota,cutoff);
  check(!quota.IsVisible&&!shown(expectedTime)&&shown("等待 Codex 更新额度记录"),"expired deadline and old allowance are cleared together");
  panel.Update(allUsage.Limit,DateTimeOffset.Now);
  check(quota.Value==39&&meter.Value==25&&Children<System.Windows.Controls.TextBlock>(card).Any(t=>t.Text=="剩余 61%"),"account quota and chat share have independent bars");
  foreach(string tab in new[]{"本月","累计","本周"}){
   var button=Children<System.Windows.Controls.Button>(card).Single(x=>object.Equals(x.Content,tab));
   button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   check(quota.Value==39&&meter.Value==(tab=="本月"?31:tab=="累计"?50:25),"period button changes only the token denominator "+tab);
  }
  check(card.AllowsTransparency&&card.WindowStyle==System.Windows.WindowStyle.None,"card uses alpha-composited vector surface");
  var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)card.Width,(int)card.Height,96,96,System.Windows.Media.PixelFormats.Pbgra32);bitmap.Render(card.Content as System.Windows.Media.Visual);var pixels=new byte[(int)card.Width*(int)card.Height*4];bitmap.CopyPixels(pixels,(int)card.Width*4,0);int partial=0;for(int y=8;y<25;y++)for(int x=8;x<25;x++){int alpha=pixels[(y*(int)card.Width+x)*4+3];if(alpha>0&&alpha<255)partial++;}
  check(pixels[3]==0&&partial>0,"rounded corner includes partially transparent edge pixels");
  CompactCounter.NativeWindow.Attach(card,owner.Handle);check(GetWindow(card.Handle,4)==owner.Handle&&(GetWindowLong(card.Handle,-20)&8)==0,"counter belongs to owner and is never globally topmost");
  bool toggled=false;
  var menu=new CompactCounter.MenuWindow(card,()=>{},()=>{},()=>{},()=>{},()=>toggled=true,true);
  menu.Show();menu.UpdateLayout();
  var toggle=Children<System.Windows.Controls.Button>(menu).Single(b=>object.Equals(b.Content,"关闭周额度提醒"));
  toggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
  check(toggled&&menu.IsDisposed,"menu toggles weekly notifications without closing card");
  menu=new CompactCounter.MenuWindow(card,()=>{},()=>{},()=>{},()=>{});menu.Show();menu.UpdateLayout();check(Children<System.Windows.Controls.Button>(menu).Count()==4,"menu exposes all four actions on themed surface");
  check(!menu.ShowActivated&&(GetWindowLong(menu.Handle,-20)&0x08000000)!=0,"opening menu does not activate a separate window");
  check(SendMessage(menu.Handle,0x21,card.Handle,IntPtr.Zero)==new IntPtr(3),"mouse clicks on menu preserve card activation");
  menu.HandleMenuKey(System.Windows.Input.Key.Escape,System.Windows.Input.ModifierKeys.None);check(menu.IsDisposed&&!card.IsDisposed,"Escape dismisses menu while keeping card open");
  int chosen=0;menu=new CompactCounter.MenuWindow(card,()=>chosen=1,()=>chosen=2,()=>chosen=3,()=>chosen=4);menu.Show();menu.HandleMenuKey(System.Windows.Input.Key.Down,System.Windows.Input.ModifierKeys.None);menu.HandleMenuKey(System.Windows.Input.Key.Down,System.Windows.Input.ModifierKeys.None);menu.HandleMenuKey(System.Windows.Input.Key.Enter,System.Windows.Input.ModifierKeys.None);check(chosen==2&&menu.IsDisposed,"keyboard selection invokes intended menu action and closes popup");
  menu=new CompactCounter.MenuWindow(card,()=>{},()=>{},()=>{},()=>{});menu.Show();card.Left+=10;check(menu.IsDisposed&&!card.IsDisposed,"moving owner dismisses menu without closing card");
  var data=new CompactCounter.CounterSnapshot();var names=new System.Collections.Generic.Dictionary<string,string>{{"a","示例聊天"},{"b","第二个聊天"}};data.Counts["a"]=1;data.Counts["b"]=0;data.Complete.Add("a");data.Complete.Add("b");data.Events.Add(new CompactCounter.Entry{Session="a",Kind="compacted",Time="2026-11-16T00:00:00Z"});
  var history=new CompactCounter.HistoryWindow{Owner=card};history.RefreshData(data,names,"a");history.Show();history.UpdateLayout();var input=Children<System.Windows.Controls.TextBox>(history).First();var lists=Children<System.Windows.Controls.ListBox>(history).ToArray();input.Text="不存在";check(lists[0].Items.Count==0,"history search filters sessions without modifying records");input.Text="";lists[0].SelectedIndex=1;check(lists[1].Items.Count==0,"selecting a zero-event session displays empty history");
  var stats=new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"a",81},{"b",19}});
  history.RefreshData(data,names,"a",stats);
  check(Children<System.Windows.Controls.TextBlock>(history).Any(t=>t.Text==stats.Detail("b")),"history shows selected chat usage even without compactions");
  var historyMeter=Children<System.Windows.Controls.ProgressBar>(history).Single();
  check(historyMeter.IsVisible && historyMeter.Value==19,"history meter follows selection instead of the active chat");
  stats=new TokenUsage(new System.Collections.Generic.Dictionary<string,long>{{"a",81},{"b",20}});
  history.RefreshData(data,names,"a",stats);
  check(lists[0].SelectedIndex==1&&Children<System.Windows.Controls.TextBlock>(history).Any(t=>t.Text==stats.Detail("b")),"usage refresh preserves selection and updates exact figures");
  check(Math.Abs(historyMeter.Value-2000.0/101)<0.00001,"history meter refreshes using the new denominator");
  var allButton=Children<System.Windows.Controls.Button>(history).Single(button=>object.Equals(button.Content,"全部"));
  allButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
  check(Math.Abs(historyMeter.Value-8100.0/101)<0.00001,"all events view restores active chat share");
  var export=new CompactCounter.ExportWindow(history,data.Events);export.Show();export.UpdateLayout();check(export.AllowsTransparency&&!export.Topmost&&export.Owner==history,"export panel shares appearance and owner hierarchy");export.Close();var notice=new CompactCounter.NoticeWindow(history,"无法保存","请选择可写入的位置。");notice.Show();notice.UpdateLayout();check(notice.Owner==history&&!notice.Topmost,"nested notice stays in its application window group");notice.Close();history.Close();card.Close();owner.Close();
 }
}

static class UsageChecks {
 [System.Runtime.InteropServices.DllImport("winsqlite3.dll",CallingConvention=System.Runtime.InteropServices.CallingConvention.Cdecl)]static extern int sqlite3_open(byte[] path,out IntPtr db);
 [System.Runtime.InteropServices.DllImport("winsqlite3.dll",CallingConvention=System.Runtime.InteropServices.CallingConvention.Cdecl)]static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr cb,IntPtr arg,IntPtr error);
 [System.Runtime.InteropServices.DllImport("winsqlite3.dll",CallingConvention=System.Runtime.InteropServices.CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
 static void Fixture(string path,string sql){
  IntPtr db;
  if(sqlite3_open(Encoding.UTF8.GetBytes(path+"\0"),out db)!=0)throw new IOException("fixture open");
  try{if(sqlite3_exec(db,Encoding.UTF8.GetBytes(sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)!=0)throw new IOException("fixture sql");}
  finally{sqlite3_close(db);}
 }
 public static void Run(string home,string a,string b,Action<bool,string> check){
  string parent=Directory.CreateDirectory(Path.Combine(home,"用量测试")).FullName;
  check(TokenIndex.Read(parent).Short(null)=="—"&&Directory.GetFiles(parent).Length==0,"missing index is unknown and no database is created");
  string path=Path.Combine(parent,"state_10.sqlite");
  Fixture(Path.Combine(parent,"state_9.sqlite"),"CREATE TABLE threads(id TEXT,tokens_used INTEGER); INSERT INTO threads VALUES('"+a+"',123);");
  Fixture(path,"CREATE TABLE threads(id TEXT PRIMARY KEY,tokens_used INTEGER,archived INTEGER); INSERT INTO threads VALUES('"+a+"',3000000000,0),('"+b+"',1000000000,1),('invalid',50,0),('33333333-3333-4333-8333-333333333333',-1,0),('44444444-4444-4444-8444-444444444444',NULL,0);");
  byte[] original=File.ReadAllBytes(path);
  var u=TokenIndex.Read(parent);
  check(u.Count==2&&u.Total==4000000000m&&u.Short(a)=="30 亿"&&u.Short(b)=="10 亿","latest index only, archived included, invalid rows skipped and 64-bit values supported");
  check(u.Share(a)=="75%"&&u.Share(b)=="25%"&&u.Detail(a).Contains("3,000,000,000"),"switching chat resolves exact cumulative usage and share");
  check(u.SameRows(TokenIndex.Read(parent))&&File.ReadAllBytes(path).SequenceEqual(original),"repeated reads neither double count nor change database");
  Fixture(path,"UPDATE threads SET tokens_used=tokens_used+100 WHERE archived=0 AND tokens_used>=0;");
  var fresh=TokenIndex.Read(parent);
  check(fresh.Total==4000000100m&&!u.SameRows(fresh),"new cumulative total replaces previous snapshot");
  Fixture(path,"UPDATE threads SET tokens_used=0 WHERE tokens_used>=0;");
  var zero=TokenIndex.Read(parent);
  check(zero.Short(a)=="0"&&zero.Short(null)=="0"&&zero.Share(a)==""&&zero.Short("missing")=="—","zero differs from unavailable and has no undefined percentage");
  File.WriteAllText(Path.Combine(parent,"state_11.sqlite"),"invalid");
  check(TokenIndex.Read(parent).Status!=""&&TokenIndex.Read(parent).Short(null)=="—","unreadable index does not report false zero or reuse previous version");
 }
}

static class PeriodChecks {
 static string Event(DateTimeOffset at,long n,string rates="null"){
  return "{\"timestamp\":\""+at.UtcDateTime.ToString("O")+"\",\"ordinal\":1,\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"total_tokens\":"+n+"},\"last_token_usage\":{\"total_tokens\":123}},\"rate_limits\":"+rates+"}}\n";
 }
 static string Rates(DateTimeOffset reset,int percent){
  return "{\"limit_id\":\"codex\",\"primary\":{\"used_percent\":94,\"window_minutes\":300,\"resets_at\":"+reset.ToUnixTimeSeconds()+"},\"secondary\":{\"used_percent\":"+percent+",\"window_minutes\":10080,\"resets_at\":"+reset.ToUnixTimeSeconds()+"}}";
 }
 public static void Run(string home,string a,string b,Action<bool,string> check){
  var dir=Directory.CreateDirectory(Path.Combine(home,"periods","sessions")).FullName;
  var now=new DateTimeOffset(new DateTime(2026,12,3,12,0,0,DateTimeKind.Local));
  var start=now.AddDays(-4);var month=PeriodIndex.MonthStart(now);var reset=start.AddDays(7);
  string path=Path.Combine(dir,"rollout-"+a+".jsonl");
  var utf8=new UTF8Encoding(false);
  string text=Event(start.AddSeconds(-1),100)+Event(start,150);
  for(int i=0;i<900;i++)text+=Event(start.AddMinutes(i+1),180);
  text+=Event(month.AddTicks(-1),400)+Event(month,500)+Event(now.AddMinutes(-2),650,Rates(reset,34))+Event(now.AddMinutes(-1),700,Rates(reset,39));
  File.WriteAllText(path,text+Event(now,800,Rates(reset,88)).TrimEnd(),utf8);
  var values=new System.Collections.Generic.Dictionary<string,long>{{a,700},{b,200}};
  var all=new TokenUsage(values);
  all.Dates[a]=new PeriodDates{Created=start.AddDays(-30).ToUnixTimeSeconds(),Updated=now.ToUnixTimeSeconds()};
  all.Dates[b]=new PeriodDates{Created=now.AddDays(-1).ToUnixTimeSeconds(),Updated=now.ToUnixTimeSeconds()};
  File.SetLastWriteTimeUtc(path,now.UtcDateTime);
  var index=new PeriodIndex(dir);
  index.Populate(all,now);
  check(all.Limit!=null&&all.Limit.Used==39&&all.Limit.Reset==reset,"last complete 7-day snapshot wins over 5-hour and partial events");
  check(all.Week.Total==800&&all.Week.Raw(a)==600&&all.Week.Raw(b)==200,"weekly boundary includes exact reset and excludes prior lifetime tokens");
  check(all.Month.Total==500&&all.Month.Raw(a)==300,"month starts at local midnight even when the week spans two months");
  check(all.Total==900&&all.Week.Missing==0&&all.Month.Missing==0,"period calculations preserve lifetime totals");
  index.Populate(all,now);
  check(all.Week.Total==800&&all.Month.Total==500,"repeated scans and duplicate usage snapshots do not add consumption");
  index.Populate(all,reset);
  check(all.Limit==null&&all.Week.Short(null)=="—","expired quota is not reused after reset");
  File.WriteAllText(path,Event(now,700,Rates(reset,39)),utf8);
  File.SetLastWriteTimeUtc(path,now.UtcDateTime);
  index=new PeriodIndex(dir);index.Populate(all,now);
  check(all.Week.Missing==1&&all.Week.Short(a)=="—"&&all.Week.Short(null).StartsWith("≥"),"missing baseline is not misreported as zero or lifetime usage");
  File.WriteAllText(path,Event(now,700,Rates(reset,39).Replace("\"codex\"","\"other\"")),utf8);
  File.SetLastWriteTimeUtc(path,now.UtcDateTime);
  new PeriodIndex(dir).Populate(all,now);
  check(all.Limit==null,"non-Codex rate buckets cannot supply weekly quota");
 }
}
