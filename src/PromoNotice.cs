using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace CompactCounter {
// Only the external announcement checker needs network access. A weekly
// quota snapshot can never create a promotion or confirm a personal grant.
internal sealed class PromoNotice {
 internal string Title,Summary,Source;
 internal DateTimeOffset Published,Expires;
 static readonly Regex Post=new Regex(@"\Ahttps://(?:x|twitter)\.com/(thsottiaux|OpenAI|OpenAIDevs)/status/[0-9]{1,22}\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 static readonly Regex Article=new Regex(@"\Ahttps://(?:help\.|developers\.)?openai\.com/[a-zA-Z0-9_/-]+(?:#[a-zA-Z0-9_-]+)?\z",RegexOptions.CultureInvariant);
 static bool Stamp(string value,out DateTimeOffset stamp){
  return DateTimeOffset.TryParseExact(value,new[]{"yyyy-MM-dd'T'HH:mm:ssK","yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"},CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp)
    && Regex.IsMatch(value,@"(?:Z|[+-]\d\d:\d\d)\z");
 }
 internal static PromoNotice Read(string folder,string kind,DateTimeOffset now){
  try {
   string path=Path.Combine(folder,"promo-"+kind+".json");
   if(!File.Exists(path))return null;
   string raw;
   using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
    if(f.Length>4096)return null;
    using(var reader=new StreamReader(f,new UTF8Encoding(false,true)))raw=reader.ReadToEnd();
   }
   var data=new JavaScriptSerializer{RecursionLimit=3,MaxJsonLength=4096}.Deserialize<Dictionary<string,string>>(raw);
   if(data==null||data.Count!=5||data["kind"]!=kind)return null;
   var n=new PromoNotice{Summary=data["summary"].Trim(),Source=data["source"]};
   if(n.Summary.Length==0||n.Summary.Length>80||Regex.IsMatch(n.Summary,@"[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]"))return null;
   if(!Stamp(data["published"],out n.Published)||!Stamp(data["expires"],out n.Expires)
      ||n.Published>now||n.Expires<=now||n.Expires-n.Published>TimeSpan.FromDays(31))return null;
   var match=Post.Match(n.Source);
   if(!match.Success&&!Article.IsMatch(n.Source))return null;
   bool tibo=match.Success&&match.Groups[1].Value.Equals("thsottiaux",StringComparison.OrdinalIgnoreCase);
   n.Title=(tibo?"Tibo":"OpenAI")+" · "+(kind=="banked"?"赠送重置卡":"临时额度重置");
   return n;
  }catch(Exception){return null;} // Optional feed may be missing, incomplete or locked.
 }
 internal string Key {get{return String.Join("\n",Title,Summary,Source,Published.UtcDateTime.Ticks.ToString(),Expires.UtcDateTime.Ticks.ToString());}}
 internal Border CreateView(Window owner){
  var layout=new StackPanel();
  var row=new Grid{Height=23};
  var title=Ui.Label(Title,12,Ui.Accent);title.FontWeight=FontWeights.SemiBold;
  row.Children.Add(title);
  var link=Ui.Button("原文 ↗",()=>{
   try{Process.Start(new ProcessStartInfo(Source){UseShellExecute=true});}
   catch{new NoticeWindow(owner,"无法打开公告",Source).ShowDialog();}
  });
  link.Padding=new Thickness(4,0,4,0);link.FontSize=11;link.Foreground=Ui.Accent;link.HorizontalAlignment=HorizontalAlignment.Right;
  link.ToolTip=Source;System.Windows.Automation.AutomationProperties.SetName(link,Title+" 原文");
  row.Children.Add(link);layout.Children.Add(row);
  var summary=Ui.Label(Summary,11.5,Ui.Text);
  summary.TextWrapping=TextWrapping.Wrap;summary.LineHeight=17;summary.MaxHeight=34;
  summary.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
  layout.Children.Add(summary);
  var tip=Ui.Label(Summary+"\n发布于 "+Published.LocalDateTime.ToString("yyyy/MM/dd HH:mm")+"（本机时间）\n适用情况请以账号页面为准",12,Ui.Text);
  tip.TextWrapping=TextWrapping.Wrap;tip.MaxWidth=265;
  return new Border{Background=Ui.Tint,CornerRadius=new CornerRadius(11),Padding=new Thickness(10,5,7,6),
    Margin=new Thickness(0,6,6,0),Height=70,Child=layout,ToolTip=tip};
 }
}
}
