using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;

sealed class BalanceLine {
 public string Kind, Currency, Name, Status, Expires, Scope, Type;
 public decimal? Amount, Original;
 public string Text { get { return Kind+" · "+(Amount.HasValue?Currency+" "+Amount.Value.ToString("0.00",CultureInfo.InvariantCulture):Kind=="优惠券"&&(Type=="discount"||Type=="full-reduction")?"非现金优惠":"金额未知")+(String.IsNullOrEmpty(Name)?"":" · "+Name)+(String.IsNullOrEmpty(Expires)?"":" · 到期 "+Expires)+(String.IsNullOrEmpty(Status)?"":" · "+Status); } }
}
sealed class BalanceView {
 public string Provider; public DateTimeOffset? AsOf; public bool? Available;
 public List<BalanceLine> Lines=new List<BalanceLine>();
 public string Note;public bool CouponPartial;
 public string Primary { get { int currencyCount=0;string first=null;foreach(var l in Lines)if(l.Kind=="总余额"||l.Kind=="账号可用余额"){currencyCount++;if(first==null)first=l.Text;}if(first!=null)return first+(currencyCount>1?" + "+(currencyCount-1)+" 币种":""); return Lines.Count>0?Lines[0].Text:"未同步"; } }
 public string Secondary { get { if(Provider=="deepseek"){var parts=new List<string>();foreach(var l in Lines)if(l.Kind=="赠送余额"||l.Kind=="充值余额"){if(parts.Count<2)parts.Add(l.Kind+" "+l.Currency+" "+(l.Amount.HasValue?l.Amount.Value.ToString("0.00",CultureInfo.InvariantCulture):"未知"));}return String.Join(" / ",parts.ToArray());}int n=0;BalanceLine first=null;string cash="现金未知";foreach(var l in Lines)if(l.Kind=="现金余额"&&l.Amount.HasValue)cash="现金 "+l.Currency+" "+l.Amount.Value.ToString("0.00",CultureInfo.InvariantCulture);foreach(var l in Lines)if(l.Kind=="优惠券"){n++;if(first==null)first=l;}return first==null?cash+(CouponPartial?" / 券查询未完整":" / 无活动券"):n==1?cash+" / "+"优惠券 "+first.Currency+" "+(first.Amount.HasValue?first.Amount.Value.ToString("0.00",CultureInfo.InvariantCulture):"非现金或未知"):cash+" / 优惠券 "+first.Currency+" "+(first.Amount.HasValue?first.Amount.Value.ToString("0.00",CultureInfo.InvariantCulture):"未知")+" 等 "+n+" 张"+(CouponPartial?"（不完整）":""); } }
}
interface IBalanceAdapter { string Id {get;} string Label {get;} string IconId {get;} BalanceView Parse(string data); void Sync(string root,ProviderSettings cfg); }
sealed class ProviderSettings {
 public string Provider="none"; public string NodePath="node.exe"; public string CliPath=""; public bool AutoRefresh=false; public string LogDirectory="";
}
static class BalanceJson {
 public static readonly JavaScriptSerializer J=new JavaScriptSerializer{MaxJsonLength=4194304};
 public static Dictionary<string,object> Obj(object o){return o as Dictionary<string,object>;}
 public static object Get(Dictionary<string,object> d,string k){object v;return d!=null&&d.TryGetValue(k,out v)?v:null;}
 public static string Str(object o){return o==null?"":Convert.ToString(o,CultureInfo.InvariantCulture);}
 public static decimal? Num(object o){decimal n;return o!=null&&Decimal.TryParse(Str(o),NumberStyles.Number,CultureInfo.InvariantCulture,out n)?n:(decimal?)null;}
 public static DateTimeOffset? Date(object o){DateTimeOffset d;return DateTimeOffset.TryParse(Str(o),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out d)?d:(DateTimeOffset?)null;}
 public static IEnumerable<object> Arr(object o){return o as System.Collections.IEnumerable==null?new object[0]:Array(o);}
 static IEnumerable<object> Array(object o){if(o is string||o is Dictionary<string,object>)yield break;foreach(object x in (System.Collections.IEnumerable)o)yield return x;}
 public static Dictionary<string,object> Read(string s){return J.Deserialize<Dictionary<string,object>>(s);}
 public static string SafeRead(string p){var f=new FileInfo(p);if(!f.Exists||f.Length>4194304)throw new IOException();return File.ReadAllText(p,Encoding.UTF8);}
 public static void Atomic(string p,string s){string tmp=p+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(tmp,s,new UTF8Encoding(false));try{if(File.Exists(p))File.Replace(tmp,p,null);else File.Move(tmp,p);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
 public static string Currency(object value){string s=Str(value);return System.Text.RegularExpressions.Regex.IsMatch(s,@"^[A-Z]{3}$")?s:"币种未知";}
 public static BalanceLine Line(string kind,string currency,object amount){return new BalanceLine{Kind=kind,Currency=currency,Amount=Num(amount)};}
}
sealed class DeepSeekAdapter:IBalanceAdapter {
 public string IconId{get{return "deepseek";}} public string Id{get{return "deepseek";}} public string Label{get{return "DeepSeek 官方";}}
 public BalanceView Parse(string data){
  var d=BalanceJson.Read(data);if(BalanceJson.Str(BalanceJson.Get(d,"provider"))!=Id)throw new FormatException();var raw=BalanceJson.Obj(BalanceJson.Get(d,"data"));if(raw==null||!(BalanceJson.Get(raw,"is_available") is bool))throw new FormatException();
  var v=new BalanceView{Provider=Id,AsOf=BalanceJson.Date(BalanceJson.Get(d,"as_of")),Available=(bool)BalanceJson.Get(raw,"is_available"),Note="每种币种分别列示；总余额包含赠送与充值，不重复相加。未提供每日账单接口。"};
  foreach(var o in BalanceJson.Arr(BalanceJson.Get(raw,"balance_infos"))){var x=BalanceJson.Obj(o);if(x==null)continue;string cur=BalanceJson.Currency(BalanceJson.Get(x,"currency"));foreach(var kv in new[]{new[]{"总余额","total_balance"},new[]{"赠送余额","granted_balance"},new[]{"充值余额","topped_up_balance"}}){var l=BalanceJson.Line(kv[0],cur,BalanceJson.Get(x,kv[1]));if(!l.Amount.HasValue)throw new FormatException();v.Lines.Add(l);}}
  if(!v.AsOf.HasValue||v.Lines.Count==0)throw new FormatException();return v;
 }
 public void Sync(string root,ProviderSettings cfg){
  string key=Credentials.Read(root);if(String.IsNullOrWhiteSpace(key))throw new InvalidOperationException();
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var req=(HttpWebRequest)WebRequest.Create("https://api.deepseek.com/user/balance");req.Method="GET";req.Headers[HttpRequestHeader.Authorization]="Bearer "+key;key=null;req.AllowAutoRedirect=false;req.Timeout=12000;req.ReadWriteTimeout=12000;req.AutomaticDecompression=DecompressionMethods.None;
  using(var response=(HttpWebResponse)req.GetResponse())using(var stream=response.GetResponseStream()){
   if(response.StatusCode!=HttpStatusCode.OK)throw new IOException();
   using(var ms=new MemoryStream()){byte[] buf=new byte[4096];int n;while((n=stream.Read(buf,0,buf.Length))>0){if(ms.Length+n>1048576)throw new IOException();ms.Write(buf,0,n);}
   var raw=BalanceJson.Read(Encoding.UTF8.GetString(ms.ToArray()));string payload=BalanceJson.J.Serialize(new{provider=Id,as_of=DateTimeOffset.UtcNow.ToString("o"),data=raw});var parsed=Parse(payload);
   // Only balance response fields are stored, never raw extra response fields.
   var rows=new List<object>();foreach(var o in BalanceJson.Arr(BalanceJson.Get(raw,"balance_infos"))){var x=BalanceJson.Obj(o);rows.Add(new{currency=BalanceJson.Currency(BalanceJson.Get(x,"currency")),total_balance=BalanceJson.Num(BalanceJson.Get(x,"total_balance")),granted_balance=BalanceJson.Num(BalanceJson.Get(x,"granted_balance")),topped_up_balance=BalanceJson.Num(BalanceJson.Get(x,"topped_up_balance"))});}
   BalanceJson.Atomic(Path.Combine(root,"balance-deepseek.json"),BalanceJson.J.Serialize(new{provider=Id,as_of=parsed.AsOf.Value.ToString("o"),data=new{is_available=parsed.Available,balance_infos=rows}}));}
  }
 }
}
sealed class BailianAdapter:IBalanceAdapter {
 public string IconId{get{return "bailian";}} public string Id{get{return "bailian";}} public string Label{get{return "阿里云百炼";}}
 public BalanceView Parse(string data){
  var d=BalanceJson.Read(data);string p=BalanceJson.Str(BalanceJson.Get(d,"provider"));if(p!=Id&&p!="Aliyun Qianwen")throw new FormatException();
  var v=new BalanceView{Provider=Id,AsOf=BalanceJson.Date(BalanceJson.Get(d,"as_of")),Note="现金与优惠券不相加；优惠券仅为 CLI 可见的有效券，具体模型适用范围和结算延迟以平台为准。"};
  var l=BalanceJson.Line("账号可用余额",BalanceJson.Currency(BalanceJson.Get(d,"currency")),BalanceJson.Get(d,"balance"));if(!l.Amount.HasValue||!v.AsOf.HasValue)throw new FormatException();v.Lines.Add(l);
  v.Lines.Add(BalanceJson.Line("现金余额",l.Currency,BalanceJson.Get(d,"cash_balance")));v.Lines.Add(BalanceJson.Line("授信额度",l.Currency,BalanceJson.Get(d,"credit_balance")));var coverage=new List<string>();foreach(var o in BalanceJson.Arr(BalanceJson.Get(d,"coupon_coverage")))coverage.Add(BalanceJson.Str(o));var failed=new List<string>();foreach(var o in BalanceJson.Arr(BalanceJson.Get(d,"coupon_failed")))failed.Add(BalanceJson.Str(o));v.CouponPartial=failed.Count>0||coverage.Count==0;v.Note+=" 查询到的券类型："+(coverage.Count==0?"旧缓存或未确认":String.Join(", ",coverage.ToArray()))+"；未成功查询："+(failed.Count==0?"无已报告错误":String.Join(", ",failed.ToArray()));
  foreach(var o in BalanceJson.Arr(BalanceJson.Get(d,"coupons"))){var x=BalanceJson.Obj(o);if(x==null)continue;var coupon=BalanceJson.Line("优惠券",BalanceJson.Currency(BalanceJson.Get(x,"currency")),BalanceJson.Get(x,"remaining"));coupon.Type=BalanceJson.Str(BalanceJson.Get(x,"type"));if(coupon.Type=="discount"||coupon.Type=="full-reduction"){coupon.Amount=null;coupon.Original=null;}coupon.Name=BalanceJson.Str(BalanceJson.Get(x,"name"));coupon.Original=coupon.Type=="discount"||coupon.Type=="full-reduction"?null:BalanceJson.Num(BalanceJson.Get(x,"total"));coupon.Expires=BalanceJson.Str(BalanceJson.Get(x,"expires"));var expiry=BalanceJson.Date(coupon.Expires);coupon.Status=expiry.HasValue&&expiry.Value<DateTimeOffset.UtcNow?"已过期":BalanceJson.Str(BalanceJson.Get(x,"status"));coupon.Scope=BalanceJson.Str(BalanceJson.Get(x,"scope"));v.Lines.Add(coupon);}return v;
 }
 public void Sync(string root,ProviderSettings cfg){
  string cli=String.IsNullOrWhiteSpace(cfg.CliPath)?Path.Combine(root,@"cli\node_modules\@qianwenai\qianwen-cli\dist\bin\qianwen.js"):cfg.CliPath;
  if(!File.Exists(cli))throw new FileNotFoundException();
  if(cli.IndexOf('"')>=0||root.IndexOf('"')>=0||cfg.NodePath.IndexOf('"')>=0)throw new InvalidOperationException();
  var p=new ProcessStartInfo(String.IsNullOrWhiteSpace(cfg.NodePath)?"node.exe":cfg.NodePath,"\""+Path.Combine(root,"sync-billing.js")+"\" \""+cli+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
  using(var proc=Process.Start(p)){if(!proc.WaitForExit(190000)){try{proc.Kill();}catch{}throw new TimeoutException();}if(proc.ExitCode!=0)throw new IOException();}
 }
}
static class Credentials {
 static string PathFor(string root){return Path.Combine(root,"deepseek-key.dpapi");}
 public static bool Present(string root){return File.Exists(PathFor(root));} public static void Forget(string root){if(Present(root))File.Delete(PathFor(root));}
 public static void Store(string root,string key){if(String.IsNullOrWhiteSpace(key)||key.Length>4096||key.IndexOfAny(new[]{'\r','\n'})>=0)throw new ArgumentException();byte[] bytes=Encoding.UTF8.GetBytes(key);try{BalanceJson.Atomic(PathFor(root),Convert.ToBase64String(ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser)));}finally{Array.Clear(bytes,0,bytes.Length);}}
 public static string Read(string root){byte[] bytes=ProtectedData.Unprotect(Convert.FromBase64String(BalanceJson.SafeRead(PathFor(root))),null,DataProtectionScope.CurrentUser);try{return Encoding.UTF8.GetString(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}}
}
sealed class BalanceService {
 readonly string root; readonly bool probe;
 public ProviderSettings Settings; public BalanceView View; public volatile bool Busy,Failed; public DateTime LastTry=DateTime.MinValue;
 public static readonly IBalanceAdapter[] Adapters={new BailianAdapter(),new DeepSeekAdapter()};
 public IBalanceAdapter Adapter{get{foreach(var a in Adapters)if(a.Id==Settings.Provider)return a;return null;}}
 public BalanceService(string root,bool probe){this.root=root;this.probe=probe;Settings=new ProviderSettings();try{Settings=BalanceJson.J.Deserialize<ProviderSettings>(BalanceJson.SafeRead(Path.Combine(root,"provider-settings.json")));}catch{}if(Settings==null)Settings=new ProviderSettings();Load();}
 public string LogDirectory{get{return Settings.LogDirectory??"";}} public string Label{get{return Adapter==null?"未配置账户":Adapter.Label;}}
 public string Status{get{if(Adapter==null)return "请先选择余额来源";if(Busy)return "正在同步 · 保留上次结果";string s=View!=null&&View.AsOf.HasValue?View.AsOf.Value.ToLocalTime().ToString("MM-dd HH:mm"):"未同步";return (Failed?"同步失败 · ":"同步 · ")+s+(View!=null&&View.AsOf.HasValue&&(DateTimeOffset.UtcNow-View.AsOf.Value).TotalMinutes>60?" · 缓存已过期":"")+(View!=null&&View.Available==false?" · 官方不可用":"");}}
 public void Load(){var a=Adapter;View=null;if(a==null)return;try{View=a.Parse(BalanceJson.SafeRead(Path.Combine(root,"balance-"+a.Id+".json")));}catch{if(a.Id=="bailian")try{View=a.Parse(BalanceJson.SafeRead(Path.Combine(root,"billing.json")));}catch{}}}
 public void Save(ProviderSettings cfg){if(Busy)throw new InvalidOperationException();BalanceJson.Atomic(Path.Combine(root,"provider-settings.json"),BalanceJson.J.Serialize(cfg));Settings=cfg;Failed=false;LastTry=DateTime.MinValue;Load();}
 public void Refresh(bool force){var a=Adapter;if(probe||a==null||Busy||(!force&&(!Settings.AutoRefresh||(DateTime.Now-LastTry).TotalMinutes<60||(View!=null&&View.AsOf.HasValue&&(DateTimeOffset.UtcNow-View.AsOf.Value).TotalMinutes<60))))return;Busy=true;Failed=false;LastTry=DateTime.Now;var cfg=Settings;ThreadPool.QueueUserWorkItem(delegate{try{a.Sync(root,cfg);}catch{Failed=true;}finally{Busy=false;}});}
 public string Detail(){if(View==null)return Label+" · "+Status;var b=new StringBuilder(Label+"\r\n"+Status+"\r\n\r\n");foreach(var l in View.Lines){b.AppendLine(l.Text);if(l.Original.HasValue)b.AppendLine("  原额 "+l.Currency+" "+l.Original.Value.ToString("0.00",CultureInfo.InvariantCulture));if(!String.IsNullOrEmpty(l.Scope))b.AppendLine("  适用范围："+l.Scope);}return b.AppendLine().AppendLine(View.Note).ToString();}
 public void AccountDialog(IWin32Window owner){if(Busy){MessageBox.Show("正在同步，请稍候。");return;}using(var f=new Form{Text="余额账户",Size=new Size(620,650),StartPosition=FormStartPosition.CenterScreen,BackColor=Color.FromArgb(43,43,43),ForeColor=Color.WhiteSmoke,Font=new Font("Microsoft YaHei UI",10)}){
  var layout=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(16)};f.Controls.Add(layout);
  Action<string> label=t=>layout.Controls.Add(new Label{Text=t,AutoSize=false,Width=550,Height=30,ForeColor=Color.WhiteSmoke});
  label("来源（分别管理，不共用凭据）");var cb=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=530};cb.Items.AddRange(new object[]{"未配置","阿里云百炼（官方 CLI）","DeepSeek 官方（API Key）"});cb.SelectedIndex=Settings.Provider=="bailian"?1:Settings.Provider=="deepseek"?2:0;layout.Controls.Add(cb);
  label("百炼：Node 可执行文件 / 官方 CLI 脚本（先在 CLI 中登录）");var node=new TextBox{Width=530,Text=Settings.NodePath};layout.Controls.Add(node);var cli=new TextBox{Width=530,Text=Settings.CliPath};layout.Controls.Add(cli);var browse=new Button{Text="选择 qianwen.js",Width=175};browse.Click+=(s,e)=>{using(var dlg=new OpenFileDialog{Filter="qianwen.js|qianwen.js|JavaScript|*.js"})if(dlg.ShowDialog(f)==DialogResult.OK)cli.Text=dlg.FileName;};layout.Controls.Add(browse);
  label("官方 API Key（仅本机 DPAPI 加密；留空保留已保存 Key）");var key=new TextBox{Width=530,UseSystemPasswordChar=true};layout.Controls.Add(key);label(Credentials.Present(root)?"已保存本机密钥":"尚未保存官方密钥");var forget=new Button{Text="忘记本机官方密钥",Width=190};forget.Click+=(s,e)=>{if(MessageBox.Show("仅删除本机加密密钥，不影响官方账号。","确认",MessageBoxButtons.YesNo)==DialogResult.Yes){try{Credentials.Forget(root);key.Clear();forget.Enabled=false;}catch{MessageBox.Show("无法删除密钥。");}}};layout.Controls.Add(forget);var auto=new CheckBox{Text="允许每小时自动刷新（仅打开余额面板时）",Checked=Settings.AutoRefresh,AutoSize=true};layout.Controls.Add(auto);
  label("本机调用日志（可选，仅读取您指定的兼容 JSONL 目录）");var log=new TextBox{Width=530,Text=Settings.LogDirectory??"",ReadOnly=true};layout.Controls.Add(log);var chooseLog=new Button{Text="选择日志目录",Width=160};chooseLog.Click+=(s,e)=>{using(var dlg=new FolderBrowserDialog{Description="仅选择您明确授权的兼容 JSONL 日志目录"})if(dlg.ShowDialog(f)==DialogResult.OK)log.Text=dlg.SelectedPath;};layout.Controls.Add(chooseLog);var clearLog=new Button{Text="断开日志目录",Width=160};clearLog.Click+=(s,e)=>log.Clear();layout.Controls.Add(clearLog);var detail=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Width=530,Height=145,Text=Detail(),BackColor=Color.FromArgb(32,32,32),ForeColor=Color.WhiteSmoke};layout.Controls.Add(detail);
  var save=new Button{Text="保存来源（不联网）",Width=200,Height=34};save.Click+=(s,e)=>{try{string selection=cb.SelectedIndex==1?"bailian":cb.SelectedIndex==2?"deepseek":"none";if(selection=="deepseek"&&!String.IsNullOrEmpty(key.Text)){Credentials.Store(root,key.Text);}key.Clear();Save(new ProviderSettings{Provider=selection,NodePath=node.Text.Trim(),CliPath=cli.Text.Trim(),AutoRefresh=auto.Checked,LogDirectory=log.Text.Trim()});f.DialogResult=DialogResult.OK;}catch{MessageBox.Show("无法保存账户设置，请检查本机权限和输入。");}};layout.Controls.Add(save);f.ShowDialog(owner);
 }}
 public static int SelfTest(){try{
 var d=new DeepSeekAdapter().Parse("{\"provider\":\"deepseek\",\"as_of\":\"2026-12-25T01:00:00Z\",\"data\":{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"10.00\",\"granted_balance\":\"2.00\",\"topped_up_balance\":\"8.00\"},{\"currency\":\"USD\",\"total_balance\":\"0\",\"granted_balance\":\"0\",\"topped_up_balance\":\"0\"}]}}");if(d.Lines.Count!=6||d.Lines[0].Amount!=10||d.Lines[5].Amount!=0)throw new Exception();
 var b=new BailianAdapter().Parse("{\"provider\":\"bailian\",\"as_of\":\"2026-12-25T01:00:00Z\",\"balance\":0,\"currency\":\"CNY\",\"coupons\":[{\"name\":\"fixture\",\"remaining\":\"2.50\",\"currency\":\"CNY\"},{\"name\":\"other\",\"remaining\":\"3.50\",\"currency\":\"USD\"}]}");if(b.Lines.Count!=5||b.Lines[0].Amount!=0||b.Lines[4].Amount!=3.5M)throw new Exception();bool rejected=false;try{new DeepSeekAdapter().Parse("{\"provider\":\"bailian\"}");}catch{rejected=true;}if(!rejected)throw new Exception();return 0;
 }catch{return 1;}}
}
