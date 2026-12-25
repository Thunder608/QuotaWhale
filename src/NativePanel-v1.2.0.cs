using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using DeepSeekBadge;
using Timer=System.Windows.Forms.Timer;
static class Program{
 [STAThread]static int Main(string[] args){
  DpiHelper.Configure();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  if(Array.IndexOf(args,"--history-probe")>=0){using(var f=new CallHistoryForm(AppDomain.CurrentDomain.BaseDirectory,new BalanceService(AppDomain.CurrentDomain.BaseDirectory,true).LogDirectory)){f.Location=new Point(-10000,-10000);f.CreateControl();f.PerformLayout();using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QA-history.png"));}}return 0;}if(Array.IndexOf(args,"--provider-selftest")>=0)return BalanceService.SelfTest();if(Array.IndexOf(args,"--zorder-selftest")>=0)return ForegroundAnchor.SelfTest();bool probe=Array.IndexOf(args,"--probe")>=0;bool created=true;
  using(var mutex=probe?null:new Mutex(true,@"Local\QuotaWhale.Widget",out created)){
   if(!created)return 0;
   using(var host=new NativePanel(AppDomain.CurrentDomain.BaseDirectory,probe)){
    if(probe)return host.Probe();
    Application.Run(host.Badge);return 0;
   }
  }
 }
}
sealed class NativePanel:IDisposable{ [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
 readonly string dir;readonly bool probe;readonly JavaScriptSerializer json=new JavaScriptSerializer();
 readonly BalanceService providers;UsageSnapshotReader reader;public readonly BadgeForm Badge;readonly HintForm hint;
 readonly Timer anchor=new Timer(),hover=new Timer(),syncTimer=new Timer(),animation=new Timer();readonly Stopwatch animClock=new Stopwatch();FileSystemWatcher fileWatch;OfficialTailAnimation tail;int activityDirty=1;DateTime lastActivityRead=DateTime.MinValue;readonly WindowMotionTracker motion;readonly ForegroundAnchor foreground;
 Form popup;CallHistoryForm history;DateTime updated=DateTime.MinValue;
 Dictionary<string,object> config=new Dictionary<string,object>();Snapshot snapshot=new Snapshot();

 bool outside,dragging,dragged,positionLocked=true;double? left,top;Point mouseStart,offset;Rectangle target;int dpi=96;
 string configPath{get{return Path.Combine(dir,"widget-settings.json");}}
 static object Val(Dictionary<string,object> d,string key){object v;return d!=null&&d.TryGetValue(key,out v)?v:null;}
 static decimal? Dec(object a){decimal d;return a!=null&&decimal.TryParse(Convert.ToString(a,CultureInfo.InvariantCulture),NumberStyles.Any,CultureInfo.InvariantCulture,out d)?d:(decimal?)null;}
 static DateTimeOffset? Date(object a){DateTimeOffset d;return a!=null&&DateTimeOffset.TryParse(Convert.ToString(a),out d)?d:(DateTimeOffset?)null;}
 Dictionary<string,object> ReadJson(string name){try{return json.Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(dir,name)));}catch{return new Dictionary<string,object>();}}
 public NativePanel(string directory,bool test){
  dir=directory;probe=test;providers=new BalanceService(dir,probe);reader=new UsageSnapshotReader(providers.LogDirectory);config=ReadJson("widget-settings.json");var pl=Val(config,"PositionLocked");positionLocked=!(pl is bool)||(bool)pl;
  outside=Val(config,"ShowDesktop") is bool&&(bool)Val(config,"ShowDesktop");var l=Dec(Val(config,"AnchorLeftDip"));var t=Dec(Val(config,"AnchorTopDip"));left=l.HasValue?(double?)l.Value:null;top=t.HasValue?(double?)t.Value:null;
  Badge=new BadgeForm();Badge.SetProvider(providers.Adapter==null?"none":providers.Adapter.IconId);Badge.Location=new Point(-10000,-10000);Badge.Text="额度组件";
  hint=new HintForm();motion=new WindowMotionTracker(Badge,hint,anchor,false);
  foreground=new ForegroundAnchor(anchor,dir,probe);anchor.Interval=500;anchor.Tick+=(s,e)=>{UpdateAnchor();attachTimer();RefreshActivity();};
  hover.Interval=200;hover.Tick+=(s,e)=>{hover.Stop();if(!dragging&&(popup==null||popup.IsDisposed))ShowHint();};
  syncTimer.Interval=1000;syncTimer.Tick+=(s,e)=>{ObserveBilling();if(popup!=null&&!popup.IsDisposed){ReadData();UpdatePopup();}else syncTimer.Stop();};
  Badge.MouseEnter+=(s,e)=>{if(!dragging){hover.Stop();hover.Start();}};
  Badge.MouseLeave+=(s,e)=>{hover.Stop();hint.Hide();};
  Badge.MouseDown+=(s,e)=>{if(e.Button!=MouseButtons.Left)return;mouseStart=BadgeForm.CursorPoint();var r=BadgeForm.WindowBounds(Badge);offset=new Point(mouseStart.X-r.Left,mouseStart.Y-r.Top);dragging=true;dragged=false;Badge.Capture=true;hint.Hide();hover.Stop();};
  Badge.MouseMove+=(s,e)=>{if(!dragging||target.IsEmpty)return;Point m=BadgeForm.CursorPoint();if(!dragged&&Math.Abs(m.X-mouseStart.X)+Math.Abs(m.Y-mouseStart.Y)<5)return;dragged=true;if(positionLocked)return;var pos=BadgeForm.ClampToContent(target,m.X-offset.X,m.Y-offset.Y,Badge.Width,DpiHelper.Scale(42,dpi));BadgeForm.PlaceNoActivate(Badge,pos.X,pos.Y);};
  Badge.MouseUp+=(s,e)=>{if(!dragging)return;dragging=false;Badge.Capture=false;if(dragged&&!positionLocked){Rectangle r=BadgeForm.WindowBounds(Badge);left=(r.Left-target.Left)*96.0/dpi;top=(r.Top-target.Top)*96.0/dpi;Save();}else if(!dragged&&e.Button==MouseButtons.Left)OpenPopup();};
    animation.Interval=100;animation.Tick+=(s,e)=>{if(!Badge.Visible||snapshot.ActiveCalls==0){StopAnimation();return;}if(providers.Settings.Provider=="deepseek"){if(tail!=null)Badge.SetTail(tail.At(animClock.ElapsedMilliseconds));}else Badge.SetActivePulse((int)(animClock.ElapsedMilliseconds/250)%4);};
  Badge.VisibleChanged+=(s,e)=>{Interlocked.Exchange(ref activityDirty,1);if(!Badge.Visible)StopAnimation();};
  Badge.Shown+=(s,e)=>{if(!probe)StartLogWatcher();UpdateAnchor();anchor.Start();};
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
 bool AnimationsEnabled(){try{int v;return !SystemParametersInfo(0x1042,0,out v,0)||v!=0;}catch{return true;}}
 void StartLogWatcher(){
  try{if(fileWatch!=null){fileWatch.Dispose();fileWatch=null;}if(String.IsNullOrWhiteSpace(providers.LogDirectory)||!Directory.Exists(providers.LogDirectory))return;fileWatch=new FileSystemWatcher(providers.LogDirectory,"*.jsonl");fileWatch.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;fileWatch.Changed+=(s,e)=>Interlocked.Exchange(ref activityDirty,1);fileWatch.Created+=(s,e)=>Interlocked.Exchange(ref activityDirty,1);fileWatch.Deleted+=(s,e)=>Interlocked.Exchange(ref activityDirty,1);fileWatch.Renamed+=(s,e)=>Interlocked.Exchange(ref activityDirty,1);fileWatch.Error+=(s,e)=>Interlocked.Exchange(ref activityDirty,1);fileWatch.EnableRaisingEvents=true;}catch{}
 }
 void RefreshActivity(){
  if(probe||!Badge.Visible){StopAnimation();return;}
  bool dirty=Interlocked.Exchange(ref activityDirty,0)!=0;
  double elapsed=(DateTime.Now-lastActivityRead).TotalSeconds;
  if(dirty||(snapshot.ActiveCalls>0&&elapsed>=3)||elapsed>=30){
   try{snapshot=reader.Read();lastActivityRead=DateTime.Now;}catch{}
  }
  if(snapshot.ActiveCalls>0&&Badge.Visible){
   try{if(providers.Settings.Provider!="deepseek"){if(!AnimationsEnabled()){Badge.SetActivePulse(1);return;}if(!animation.Enabled){animClock.Restart();animation.Start();}return;}if(tail==null)tail=new OfficialTailAnimation(Path.Combine(dir,"DeepSeek-running-whale-official.png"));if(!AnimationsEnabled()){animation.Stop();Badge.SetTail(tail.At(0));return;}if(!animation.Enabled){animClock.Restart();Badge.SetTail(tail.At(0));animation.Start();}}catch{StopAnimation();}
  }else if(animation.Enabled||tail!=null)StopAnimation();
 }
 void StopAnimation(){animation.Stop();animClock.Stop();if(!Badge.IsDisposed){Badge.SetTail(null);Badge.SetActivePulse(0);}}
 void attachTimer(){int d=motion.Holding?75:(Badge.Visible?500:1000);if(anchor.Interval!=d)anchor.Interval=d;}
 int Scale(int n){return Math.Max(1,(int)Math.Round(n*dpi/120.0));}
 void Save(){if(probe)return;try{config["ShowDesktop"]=outside;config["AnchorLeftDip"]=left;config["AnchorTopDip"]=top;config["HitAreaDip"]=44;config["PositionLocked"]=positionLocked;string tmp=configPath+".new";File.WriteAllText(tmp,json.Serialize(config),new System.Text.UTF8Encoding(false));if(File.Exists(configPath))File.Replace(tmp,configPath,null);else File.Move(tmp,configPath);}catch{}}
 void UpdateAnchor(){
  if(dragging||(popup!=null&&!popup.IsDisposed&&popup.Visible))return;
  uint pid;var r=BadgeForm.ContentBounds(out pid);bool app=false;
  try{if(pid!=0)using(var p=Process.GetProcessById((int)pid))app=String.Equals(p.ProcessName,"ChatGPT",StringComparison.OrdinalIgnoreCase)||String.Equals(p.ProcessName,"Codex",StringComparison.OrdinalIgnoreCase);}catch{}
  if(app&&r.Width>100&&r.Height>100){motion.Observe(WindowMotionTracker.ForegroundHandle(),pid,r);if(motion.Holding){hint.Hide();Badge.Hide();return;}}
  else{motion.ClearTarget();if(outside)r=Screen.PrimaryScreen.WorkingArea;else{hint.Hide();Badge.Hide();return;}}
  if(r.Width<100||r.Height<100)return;target=r;dpi=DpiHelper.ForegroundDpi();if(dpi<96)dpi=96;
  int size=DpiHelper.Scale(44,dpi);if(Badge.Width!=size)Badge.Size=new Size(size,size);hint.SetDpi(dpi);
  int x=!positionLocked&&left.HasValue?r.Left+DpiHelper.Scale((int)Math.Round(left.Value),dpi):r.Left+DpiHelper.Scale(178,dpi);
  int y=!positionLocked&&top.HasValue?r.Top+DpiHelper.Scale((int)Math.Round(top.Value),dpi):r.Bottom-DpiHelper.Scale(52,dpi);
  Point p2=BadgeForm.ClampToContent(r,x,y,size,DpiHelper.Scale(42,dpi));Rectangle actual=BadgeForm.WindowBounds(Badge);
  if(!Badge.Visible||actual.Left!=p2.X||actual.Top!=p2.Y){if(!Badge.Visible)Badge.Show();BadgeForm.PlaceNoActivate(Badge,p2.X,p2.Y);hint.Hide();} if(app)foreground.EnsureAbove(Badge,WindowMotionTracker.ForegroundHandle());
 }
 void ReadData(){if((DateTime.Now-updated).TotalSeconds<2)return;updated=DateTime.Now;snapshot=reader.Read();providers.Load();providers.Refresh(false);}
 void ObserveBilling(){}
 void StartBilling(bool force){providers.Refresh(force);}
 string Balance(){return providers.View==null?"未同步":providers.View.Primary;}
 string Last(){if(String.IsNullOrWhiteSpace(providers.LogDirectory))return "上一轮 · 未接入本机日志";return "上一轮 · "+(snapshot.LatestTotal.HasValue?snapshot.LatestTotal.Value.ToString("N0")+" tokens":"用量未返回");}
 string IO(){if(String.IsNullOrWhiteSpace(providers.LogDirectory))return "在账户管理中选择日志目录";return "输入 "+(snapshot.LatestInput.HasValue?snapshot.LatestInput.Value.ToString("N0"):"未知")+" · 输出 "+(snapshot.LatestOutput.HasValue?snapshot.LatestOutput.Value.ToString("N0"):"未知");}
 string Daily(){if(providers.Settings.Provider!="bailian")return "官方每日账单 · 未提供";try{var status=ReadJson("daily-bailian-status.json");if(Val(status,"complete") is bool&&!(bool)Val(status,"complete"))return "官方账单 · 分页未完整获取";var d=ReadJson("daily-bailian.json");if(Convert.ToString(Val(d,"provider"))!="bailian"||!(Val(d,"complete") is bool)||!(bool)Val(d,"complete"))return "官方账单 · 未同步或未确认完整";var date=Convert.ToString(Val(d,"date"));var rows=new List<string>();foreach(var o in BalanceJson.Arr(Val(d,"currencies"))){var r=BalanceJson.Obj(o);rows.Add(BalanceJson.Str(BalanceJson.Get(r,"currency"))+" 实付 "+BalanceJson.Str(BalanceJson.Get(r,"cash_payable"))+" / 抵扣 "+BalanceJson.Str(BalanceJson.Get(r,"coupon_spent")));}return "北京账单 "+date+" · "+(rows.Count==0?"暂无已入账明细":String.Join("；",rows.ToArray()));}catch{return "官方账单 · 未同步";}}
 string Sync(){return providers.Status;}
 string LocalText(){if(String.IsNullOrWhiteSpace(providers.LogDirectory))return "本机记录 · 未接入";if(snapshot.SessionCount==0)return "本机记录 · 暂无兼容记录";return "本机记录 · "+snapshot.TodayTotal.ToString("N0")+" tokens";}
 void ShowHint(){ReadData();hint.SetLines(providers.Label+" · "+Balance(),Last());var rect=BadgeForm.WindowBounds(Badge);var wa=Screen.FromRectangle(rect).WorkingArea;int x=Math.Max(wa.Left,Math.Min(rect.Left+(rect.Width-hint.Width)/2,wa.Right-hint.Width));int y=rect.Top-hint.Height-8>=wa.Top?rect.Top-hint.Height-8:Math.Min(wa.Bottom-hint.Height,rect.Bottom+8);hint.Location=new Point(x,y);if(!hint.Visible)hint.Show();BadgeForm.PlaceNoActivate(hint,x,y);}
 Label LabelRow(string name,string content,int x,int y,int w,int h,float font,bool muted){var l=new Label{Name=name,Text=content,Location=new Point(Scale(x),Scale(y)),Size=new Size(Scale(w),Scale(h)),Font=new Font("Microsoft YaHei UI",font),ForeColor=muted?Color.FromArgb(167,167,167):Color.WhiteSmoke};return l;}
 Button ButtonRow(string name,string text,int x,int y,int w,int h,Action action,bool quiet=false){var b=new Button{Name=name,Text=text,Location=new Point(Scale(x),Scale(y)),Size=new Size(Scale(w),Scale(h)),Font=new Font("Microsoft YaHei UI",10),FlatStyle=FlatStyle.Flat,ForeColor=Color.WhiteSmoke,BackColor=quiet?Color.FromArgb(43,43,43):Color.FromArgb(59,59,59),Cursor=Cursors.Hand};b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(76,76,76);PopupStyle.RoundControl(b,Scale(6));b.Click+=(s,e)=>action();return b;}
 void ClosePopup(){if(popup!=null&&!popup.IsDisposed)popup.Close();}
 void OpenPopup(){hint.Hide();if(popup!=null&&!popup.IsDisposed){ClosePopup();return;}ReadData();BuildPopup();popup.Show();syncTimer.Start();}
 void BuildPopup(){
  var f=new Form{Text="额度组件 1.1.3 试验",FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,StartPosition=FormStartPosition.Manual,Size=new Size(Scale(390),Scale(430)),KeyPreview=true,BackColor=Color.FromArgb(43,43,43),ForeColor=Color.WhiteSmoke};popup=f;
  var r=BadgeForm.WindowBounds(Badge);var wa=Screen.FromRectangle(r).WorkingArea;int x=Math.Max(wa.Left,Math.Min(r.Left,wa.Right-f.Width));int y=r.Top-f.Height-8>=wa.Top?r.Top-f.Height-8:Math.Max(wa.Top,Math.Min(r.Bottom+8,wa.Bottom-f.Height));f.Location=new Point(x,y);
  f.Controls.AddRange(new Control[]{LabelRow("title",providers.Label,18,13,354,25,12,true),LabelRow("balance",Balance(),18,41,354,32,14,false),LabelRow("breakdown",providers.View==null?"请选择来源后同步":providers.View.Secondary,18,75,354,24,9,true),LabelRow("last",Last(),18,110,354,28,12,false),LabelRow("lastdetails",IO(),18,140,354,22,9,true),LabelRow("daily",Daily(),18,171,354,47,9,false),LabelRow("local",LocalText(),18,221,354,25,9,true),LabelRow("sync",Sync(),18,247,354,25,9,true)});
  var line=new Label{Location=new Point(Scale(18),Scale(278)),Size=new Size(Scale(322),1),BackColor=Color.FromArgb(70,70,70)};f.Controls.Add(line);
  var check=new ToggleCheckBox{Name="desktop",Text="在其他应用中也显示圆球",Location=new Point(Scale(18),Scale(288)),Size=new Size(Scale(322),Scale(26)),Font=new Font("Microsoft YaHei UI",10),Checked=outside};check.CheckedChanged+=(s,e)=>{outside=check.Checked;Save();};f.Controls.Add(check);
  f.Controls.AddRange(new Control[]{ButtonRow("position",positionLocked?"解锁位置":"固定位置",18,323,100,32,()=>{positionLocked=!positionLocked;left=top=null;Save();ClosePopup();}),ButtonRow("refresh","同步余额",124,323,100,32,()=>{StartBilling(true);UpdatePopup();}),ButtonRow("details","调用记录 ↗",230,323,110,32,()=>{ClosePopup();OpenAux(true);}),ButtonRow("accounts","账户管理",18,366,214,38,()=>{ClosePopup();OpenAux(false);}),ButtonRow("quit","退出组件",240,366,100,38,()=>{ClosePopup();Badge.Close();},true)});
  PopupStyle.Round(f,Scale(12));f.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)ClosePopup();};f.Deactivate+=(s,e)=>ClosePopup();f.FormClosed+=(s,e)=>{syncTimer.Stop();popup=null;};
 }
 void UpdatePopup(){if(popup==null||popup.IsDisposed)return;popup.Controls["title"].Text=providers.Label;popup.Controls["balance"].Text=Balance();popup.Controls["breakdown"].Text=providers.View==null?"请选择来源后同步":providers.View.Secondary;popup.Controls["last"].Text=Last();popup.Controls["lastdetails"].Text=IO();popup.Controls["daily"].Text=Daily();popup.Controls["local"].Text=LocalText();popup.Controls["sync"].Text=Sync();}
 void OpenAux(bool record){if(probe)return;if(!record){providers.AccountDialog(null);reader=new UsageSnapshotReader(providers.LogDirectory);snapshot=new Snapshot();lastActivityRead=DateTime.MinValue;StartLogWatcher();if(history!=null&&!history.IsDisposed)history.Close();Badge.SetProvider(providers.Settings.Provider);StopAnimation();updated=DateTime.MinValue;return;}if(history!=null&&!history.IsDisposed){history.Activate();return;}history=new CallHistoryForm(dir,providers.LogDirectory);history.Show();}
 string OwnerArgs(){using(var p=Process.GetCurrentProcess())return " -HostPid "+p.Id+" -HostStartTicks "+p.StartTime.ToUniversalTime().Ticks;} public int Probe(){dpi=120;ReadData();BuildPopup();popup.PerformLayout();IntPtr h=popup.Handle;foreach(Control c in popup.Controls){IntPtr cc=c.Handle;}BadgeForm.PlaceNoActivate(popup,-10000,-10000);Application.DoEvents();popup.Refresh();using(var b=new Bitmap(popup.Width,popup.Height)){popup.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(Path.Combine(dir,"QA-native-provider-popup.png"));}
  using(var p=Process.GetCurrentProcess()){File.WriteAllText(Path.Combine(dir,"native-provider-probe.json"),json.Serialize(new{controls=popup.Controls.Count,positionLocked=positionLocked,positionAction=popup.Controls["position"].Text,today=snapshot.TodayTotal,latest=snapshot.LatestTotal,workingSet=p.WorkingSet64,privateBytes=p.PrivateMemorySize64,host="native prototype"}));}
  ClosePopup();return 0;
 }
 public void Dispose(){anchor.Stop();hover.Stop();syncTimer.Stop();StopAnimation();animation.Dispose();if(fileWatch!=null){fileWatch.EnableRaisingEvents=false;fileWatch.Dispose();}if(tail!=null)tail.Dispose();foreground.Dispose();motion.Dispose();ClosePopup();if(history!=null&&!history.IsDisposed)history.Close();if(!hint.IsDisposed)hint.Dispose();if(!Badge.IsDisposed)Badge.Dispose();anchor.Dispose();hover.Dispose();syncTimer.Dispose();}
}