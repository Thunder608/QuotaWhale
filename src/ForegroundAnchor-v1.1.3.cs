using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
// Track foreground transitions without inspecting windows or repeatedly forcing z-order.
internal sealed class ForegroundAnchor : IDisposable {
 delegate void Callback(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time);
 [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a,uint b,IntPtr module,Callback callback,uint pid,uint tid,uint flags);
 [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
 [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint cmd);
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd,int index);
 [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
 [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
 readonly Timer timer; readonly Callback callback; readonly string log; IntPtr hook; bool disposed; DateTime lastRepair=DateTime.MinValue; IntPtr lastTarget;
 public ForegroundAnchor(Timer timer,string dir,bool probe){this.timer=timer;log=Path.Combine(dir,"overlay-focus-events.log");callback=OnForeground;if(!probe){hook=SetWinEventHook(3,3,IntPtr.Zero,callback,0,0,2);}}
 void OnForeground(IntPtr h,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time){if(disposed)return;try{lastTarget=IntPtr.Zero;timer.Interval=75;}catch{}}
 static bool Above(IntPtr badge,IntPtr target){if(badge==IntPtr.Zero||target==IntPtr.Zero||!IsWindow(target))return false;for(IntPtr p=GetWindow(target,3);p!=IntPtr.Zero;p=GetWindow(p,3)){if(p==badge)return true;}return false;}
 static bool Topmost(IntPtr h){return (GetWindowLong(h,-20)&8)!=0;}
 static bool Repair(Form badge,IntPtr target){
  if(badge.IsDisposed||!badge.IsHandleCreated||!badge.Visible||target==IntPtr.Zero||target==badge.Handle)return false;
  IntPtr h=badge.Handle;
  if(Topmost(h)&&Above(h,target))return true;
  // Force WinForms to update a cached TopMost value if OS has demoted the window.
  badge.TopMost=false;badge.TopMost=true;
  SetWindowPos(h,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0200|0x0040);
  return Topmost(h)&&Above(h,target);
 }
 public void EnsureAbove(Form badge,IntPtr target){
  if(disposed||badge.IsDisposed||!badge.Visible||target==IntPtr.Zero)return;
  if(Topmost(badge.Handle)&&Above(badge.Handle,target))return;
  DateTime now=DateTime.UtcNow;if(lastTarget==target&&(now-lastRepair).TotalMilliseconds<1200)return;lastTarget=target;lastRepair=now;
  try{bool ok=Repair(badge,target);File.AppendAllText(log,DateTimeOffset.Now.ToString("o")+" zorder_repair "+(ok?"ok":"not_verified")+"\r\n");}catch{}
 }
 public static int SelfTest(){
  using(var target=new Form{ShowInTaskbar=false,TopMost=false,StartPosition=FormStartPosition.Manual,Left=-12000,Top=-12000,Width=80,Height=80})
  using(var badge=new Form{ShowInTaskbar=false,TopMost=false,StartPosition=FormStartPosition.Manual,Left=-12000,Top=-12000,Width=44,Height=44}){
   badge.Show();target.Show();Application.DoEvents();
   SetWindowPos(badge.Handle,new IntPtr(1),0,0,0,0,1|2|16|512);
   if(Above(badge.Handle,target.Handle))return 11;
   if(!Repair(badge,target.Handle))return 12;
   if(!Above(badge.Handle,target.Handle)||!Topmost(badge.Handle))return 13;
   return 0;
  }
 }
 public void Dispose(){if(disposed)return;disposed=true;if(hook!=IntPtr.Zero){UnhookWinEvent(hook);hook=IntPtr.Zero;}}
}