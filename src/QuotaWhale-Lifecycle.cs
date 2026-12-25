using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal static class Program {
 delegate bool EnumProc(IntPtr hwnd,IntPtr l);
 [StructLayout(LayoutKind.Sequential)]struct Rect{public int L,T,R,B;}
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p,IntPtr l);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 const string PanelFile="NativePanel-v1.2.0.exe";
 static bool GuiPresent(){
   bool found=false;int session;using(var me=Process.GetCurrentProcess())session=me.SessionId;
   EnumWindows((h,l)=>{if(!IsWindowVisible(h))return true;Rect r;if(!GetWindowRect(h,out r)||r.R-r.L<100||r.B-r.T<100)return true;
    uint id;GetWindowThreadProcessId(h,out id);if(id==0)return true;
    try{using(var p=Process.GetProcessById((int)id)){if(p.SessionId==session&&(p.ProcessName.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)||p.ProcessName.Equals("Codex",StringComparison.OrdinalIgnoreCase))){found=true;return false;}}}catch{}return true;},IntPtr.Zero);return found;
 }
 static void Log(string root,string message){try{File.AppendAllText(Path.Combine(root,"lifecycle-events.log"),DateTimeOffset.Now.ToString("o")+" "+message+Environment.NewLine);}catch{}}
 sealed class State {
   public bool ManualStop;public int MissingSeconds;public int Failures;public long RetryAfter;
   public void Resume(){ManualStop=false;Failures=0;RetryAfter=0;} public void Exit(bool crashed,long now){if(!crashed){ManualStop=true;return;}Failures++;RetryAfter=now+30000;}
   public int Step(bool present,bool alive,long now){if(present){MissingSeconds=0;return !alive&&!ManualStop&&Failures<3&&now>=RetryAfter?1:0;}
    MissingSeconds=Math.Min(10,MissingSeconds+5);if(MissingSeconds>=10){ManualStop=false;Failures=0;RetryAfter=0;return alive?-1:0;}return 0;}
 }
 static int SelfTest(){
  var s=new State();if(s.Step(true,false,0)!=1)return 10;s.Exit(false,1);
  if(s.Step(true,false,30000)!=0||s.Step(false,false,30001)!=0||s.Step(false,false,30002)!=0||s.Step(true,false,30003)!=1)return 11;
  s.Exit(true,40000);if(s.Step(true,false,50000)!=0||s.Step(true,false,70000)!=1)return 12;
  s.Exit(true,70000);s.Exit(true,100000);if(s.Step(true,false,200000)!=0)return 13;
  if(s.Step(false,true,200001)!=0||s.Step(false,true,200002)!=-1||s.Step(true,false,200003)!=1)return 14;return 0;
 }
 static Process Adopt(string f){
   int session;using(var me=Process.GetCurrentProcess())session=me.SessionId;
   foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(f))){try{if(p.SessionId==session&&p.MainModule.FileName.Equals(f,StringComparison.OrdinalIgnoreCase))return p;}catch{}p.Dispose();}return null;
 }
 [STAThread]static int Main(string[] args){
  foreach(string a in args){if(a=="--check")return GuiPresent()?0:2;if(a=="--selftest")return SelfTest();}
  string dir=AppDomain.CurrentDomain.BaseDirectory;string file=Path.Combine(dir,PanelFile);if(!File.Exists(file))return 20;
  bool created;using(var guard=new Mutex(true,@"Local\QuotaWhale.Lifecycle",out created)){
    if(!created){if(Array.IndexOf(args,"--resume")>=0)try{using(var e=EventWaitHandle.OpenExisting(@"Local\QuotaWhale.Resume"))e.Set();}catch{}return 0;} using(var resume=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QuotaWhale.Resume")){Log(dir,"listener_started");var state=new State();var clock=Stopwatch.StartNew();Process child=Adopt(file);if(child!=null)Log(dir,"component_adopted");
    while(true){
     if(child!=null&&child.HasExited){int exit=-1;try{exit=child.ExitCode;}catch{}child.Dispose();child=null;state.Exit(exit!=0,clock.ElapsedMilliseconds);Log(dir,exit==0?"component_closed":"component_exit_error");}
     int action=state.Step(GuiPresent(),child!=null,clock.ElapsedMilliseconds);
     if(action==1){try{var psi=new ProcessStartInfo(file){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=dir};child=Process.Start(psi);if(child==null)throw new IOException("launch failed");Log(dir,"component_started");}catch{state.Exit(true,clock.ElapsedMilliseconds);Log(dir,"component_start_failed");}}
     else if(action==-1&&child!=null){try{if(!child.HasExited)child.Kill();}catch{}finally{child.Dispose();child=null;Log(dir,"app_absent_component_stopped");}}
     if(resume.WaitOne(5000)){state.Resume();Log(dir,"resume_requested");}
    }
  }
 }
}
}
