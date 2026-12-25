using System;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace DeepSeekBadge {
 public sealed class WindowMotionGate {
  public const long QuietMs=180;
  private long last=long.MinValue;private bool moving;
  public void Change(long now){last=now;}
  public void Start(long now){moving=true;last=now;}
  public void End(long now){moving=false;last=now;}
  public void Clear(){moving=false;last=long.MinValue;}
  public bool Hold(long now){
   if(last==long.MinValue)return false;
   long elapsed=now-last;if(elapsed<0)return true;
   if(moving && elapsed<30000)return true;
   return elapsed<QuietMs;
  }
  public static bool SelfTest(){
   var g=new WindowMotionGate();if(g.Hold(0))return false;
   g.Start(100);if(!g.Hold(100)||!g.Hold(2000))return false;
   g.Change(2001);g.End(2002);if(!g.Hold(2181)||g.Hold(2182))return false;
   g.Change(3000);if(!g.Hold(3001)||g.Hold(3180))return false;
   g.Clear();if(g.Hold(5000))return false;
   g.Start(5000);return !g.Hold(35000);
  }
 }
 public sealed class WindowMotionTracker : IDisposable {
  delegate void Callback(IntPtr hook,uint evt,IntPtr wnd,int obj,int child,uint thread,uint time);
  [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,Callback cb,uint pid,uint tid,uint flags);
  [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Rect r);
  [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr hwnd,ref Pt p);
  [DllImport("user32.dll")]static extern void NotifyWinEvent(uint evt,IntPtr hwnd,int obj,int child);
  [StructLayout(LayoutKind.Sequential)]struct Rect{public int L,T,R,B;}
  [StructLayout(LayoutKind.Sequential)]struct Pt{public int X,Y;}
  readonly Form badge,hint;readonly Timer timer;readonly bool testOwn;
  readonly Stopwatch clock=Stopwatch.StartNew();readonly WindowMotionGate gate=new WindowMotionGate();
  readonly Callback callback;GCHandle pinned;IntPtr target;uint pid;Rectangle client;
  IntPtr h1,h2,h3;bool disposed,reentrant;
  public int EventCount{get;private set;}
  public int HookCount{get{return (h1!=IntPtr.Zero?1:0)+(h2!=IntPtr.Zero?1:0)+(h3!=IntPtr.Zero?1:0);}}
  public bool Holding{get{return gate.Hold(clock.ElapsedMilliseconds);}}
  public WindowMotionTracker(Form badge,Form hint,Timer timer,bool testOwn){this.badge=badge;this.hint=hint;this.timer=timer;this.testOwn=testOwn;callback=OnEvent;pinned=GCHandle.Alloc(callback);}
  public static IntPtr ForegroundHandle(){return GetForegroundWindow();}
  Rectangle ReadClient(IntPtr hwnd){Rect r;Pt p=new Pt();if(!GetClientRect(hwnd,out r)||!ClientToScreen(hwnd,ref p))return Rectangle.Empty;return new Rectangle(p.X,p.Y,r.R-r.L,r.B-r.T);}
  void HideNow(){if(disposed||reentrant)return;reentrant=true;try{if(hint!=null&&!hint.IsDisposed&&hint.Visible)hint.Hide();if(badge!=null&&!badge.IsDisposed&&badge.Visible)badge.Hide();if(timer!=null)timer.Interval=75;}catch{}finally{reentrant=false;}}
  void OnEvent(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time){
   if(disposed||hwnd==IntPtr.Zero||hwnd!=target||reentrant)return;
   long now=clock.ElapsedMilliseconds;
   if(evt==0x800B){if(obj!=0||child!=0)return;Rectangle r=ReadClient(hwnd);if(r.IsEmpty||r==client)return;client=r;gate.Change(now);}
   else if(evt==0x000A||evt==0x0016)gate.Start(now);
   else if(evt==0x000B||evt==0x0017)gate.End(now);
   else return;
   EventCount++;HideNow();
  }
  void Unhook(){if(h1!=IntPtr.Zero)UnhookWinEvent(h1);if(h2!=IntPtr.Zero)UnhookWinEvent(h2);if(h3!=IntPtr.Zero)UnhookWinEvent(h3);h1=h2=h3=IntPtr.Zero;}
  public void ClearTarget(){Unhook();target=IntPtr.Zero;pid=0;client=Rectangle.Empty;gate.Clear();}
  public void Observe(IntPtr hwnd,uint processId,Rectangle rect){
   if(disposed)return;
   if(hwnd==IntPtr.Zero||processId==0){ClearTarget();return;}
   long now=clock.ElapsedMilliseconds;
   if(hwnd!=target||pid!=processId){
    ClearTarget();target=hwnd;pid=processId;client=rect;
    uint flags=testOwn?0u:2u;
    h1=SetWinEventHook(0x000A,0x000B,IntPtr.Zero,callback,pid,0,flags);
    h2=SetWinEventHook(0x0016,0x0017,IntPtr.Zero,callback,pid,0,flags);
    h3=SetWinEventHook(0x800B,0x800B,IntPtr.Zero,callback,pid,0,flags);
    gate.Change(now);HideNow();
   }else if(rect!=client){client=rect;gate.Change(now);HideNow();}
  }
  public static bool TestNative(){
   using(var target=new Form())using(var badge=new Form())using(var hint=new Form())using(var timer=new Timer())
   using(var tracker=new WindowMotionTracker(badge,hint,timer,true)){
    IntPtr h=target.Handle;uint pid;using(var p=Process.GetCurrentProcess())pid=(uint)p.Id;
    var rect=tracker.ReadClient(h);tracker.Observe(h,pid,rect);
    if(tracker.HookCount!=3)return false;
    NotifyWinEvent(0x000A,h,0,0);Application.DoEvents();System.Threading.Thread.Sleep(20);Application.DoEvents();
    bool start=tracker.EventCount>=1&&tracker.Holding;
    NotifyWinEvent(0x000B,h,0,0);Application.DoEvents();System.Threading.Thread.Sleep(230);Application.DoEvents();
    bool end=tracker.EventCount>=2&&!tracker.Holding;tracker.ClearTarget();return start&&end&&tracker.HookCount==0;
   }
  }
  public void Dispose(){if(disposed)return;disposed=true;Unhook();if(pinned.IsAllocated)pinned.Free();}
 }
}
