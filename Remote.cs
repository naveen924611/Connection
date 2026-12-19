using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading;

// Ordinary interactive desktops only. Never switch desktops or elevate.
static class Interactive {
 [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(int flags,bool inherit,int access);
 [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desk);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h,int index,StringBuilder s,int n,out int needed);
 [DllImport("wtsapi32.dll",CharSet=CharSet.Unicode)] static extern bool WTSQuerySessionInformation(IntPtr server,int session,int field,out IntPtr buffer,out int length);
 [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr data);
 public static bool Ready(){
  IntPtr state;int n;
  if(!WTSQuerySessionInformation(IntPtr.Zero,-1,8,out state,out n))return false;
  try{if(n<4||Marshal.ReadInt32(state)!=0)return false;}finally{WTSFreeMemory(state);}
  return DefaultDesktop();
 }
 public static bool DefaultDesktop(){
  var desk=OpenInputDesktop(0,false,1);if(desk==IntPtr.Zero)return false;
  try{
   int n;var name=new StringBuilder(128);
   return GetUserObjectInformation(desk,2,name,256,out n)&&String.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
  }finally{CloseDesktop(desk);}
 }
}

// Type 4 messages travel only inside a mutually authenticated control stream.
// Layout: action, two normalized 16-bit coordinates and signed wheel/key value.
static class Commands {
 public const byte Move=1,Left=2,LeftUp=3,Right=4,RightUp=5,Middle=6,MiddleUp=7,Wheel=8,Down=9,Up=10,Release=11;
 public static byte[] Make(byte kind,int x=0,int y=0,int value=0){
  return new byte[]{4,kind,(byte)x,(byte)(x>>8),(byte)y,(byte)(y>>8),(byte)value,(byte)(value>>8)};
 }
 public static byte[] Mouse(byte kind,Point p,Rectangle dest,int wheel=0){
  if(dest.Width<=1||dest.Height<=1||!dest.Contains(p))return null;
  return Make(kind,(p.X-dest.X)*65535/(dest.Width-1),(p.Y-dest.Y)*65535/(dest.Height-1),wheel);
 }
 public static Point Location(byte[] packet,Rectangle screen){
  return new Point(screen.X+(int)((BitConverter.ToUInt16(packet,2)*(long)(screen.Width-1)+32767)/65535),
   screen.Y+(int)((BitConverter.ToUInt16(packet,4)*(long)(screen.Height-1)+32767)/65535));
 }
 public static bool Valid(byte[] data){
  if(data==null||data.Length!=8||data[0]!=4||data[1]<Move||data[1]>Release)return false;
  int n=BitConverter.ToInt16(data,6);
  if(data[1]==Wheel)return Math.Abs((int)n)<=2400;
  if(data[1]==Down||data[1]==Up)return n>=8&&n<255&&n!=91&&n!=92;
  return n==0;
 }
}

// Only the viewer's own focused form produces events. Merge consecutive
// pointer moves and never block the UI thread on the network.
sealed class InputSender:IDisposable {
 readonly List<byte[]> queue=new List<byte[]>();
 readonly Link link;readonly Action abort;
 bool done;
 public InputSender(Link link,Action abort){
  this.link=link;this.abort=abort;
  new Thread(Run){IsBackground=true}.Start();
 }
 public void Add(byte[] packet){
  if(!Commands.Valid(packet))return;
  lock(queue){
   if(done)return;
   if(packet[1]==Commands.Release)queue.Clear();
   if(queue.Count>=128){done=true;abort();Monitor.Pulse(queue);return;}
   if(packet[1]==Commands.Move&&queue.Count>0&&queue[queue.Count-1][1]==Commands.Move)queue[queue.Count-1]=packet;
   else queue.Add(packet);
   Monitor.Pulse(queue);
  }
 }
 void Run(){
  try{
   while(true){
    byte[] next;
    lock(queue){
     while(!done&&queue.Count==0)Monitor.Wait(queue);
     if(done)return;
     next=queue[0];queue.RemoveAt(0);
    }
    link.Send(next);
    if(next[1]==Commands.Move)Thread.Sleep(1);
   }
  }catch{abort();}
 }
 public void Dispose(){lock(queue){done=true;queue.Clear();Monitor.Pulse(queue);}}
}

sealed class RemoteInput:IDisposable {
 // x64 INPUT union
 [StructLayout(LayoutKind.Explicit,Size=40)] internal struct Input {
  [FieldOffset(0)]public uint type;
  [FieldOffset(8)]public int x;
  [FieldOffset(12)]public int y;
  [FieldOffset(16)]public int data;
  [FieldOffset(20)]public uint flags;
  [FieldOffset(8)]public ushort key;
  [FieldOffset(12)]public uint keyFlags;
 }
 [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] inputs,int size);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int id);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Bounds r);
 [StructLayout(LayoutKind.Sequential)] struct Bounds {public int l,t,r,b;}
 static readonly int self=Process.GetCurrentProcess().Id;
 readonly HashSet<int> keys=new HashSet<int>();
 readonly HashSet<int> buttons=new HashSet<int>();
 readonly Rectangle screen;
 readonly Func<bool> allowed;
 readonly string device;
 readonly Action<Input[]> deliver;
 bool disposed;
 public RemoteInput(Rectangle screen,Func<bool> allowed,Action<Input[]> test=null){
  this.screen=screen;this.allowed=allowed;deliver=test;
  if(test==null)device=App.Device(screen);
 }
 static bool Own(IntPtr h){int id;return h==IntPtr.Zero||GetWindowThreadProcessId(h,out id)==0||id==self;}
 bool KeyboardTarget(){
  var h=GetForegroundWindow();Bounds b;
  return !Own(h)&&GetWindowRect(h,out b)&&screen.IntersectsWith(Rectangle.FromLTRB(b.l,b.t,b.r,b.b));
 }
 static Input Key(int k,bool up){
  bool extended=(k>=33&&k<=40)||k==45||k==46||k==111||k==163||k==165;
  return new Input{type=1,key=(ushort)k,keyFlags=(up?2u:0u)|(extended?1u:0u)};
 }
 void Emit(params Input[] data){
  if(deliver!=null){deliver(data);return;}
  if(SendInput((uint)data.Length,data,40)!=data.Length)throw new IOException("Windows blocked control. End the session and check the foreground window.");
 }
 public void Apply(byte[] data){
  if(!Commands.Valid(data)||disposed||!allowed())throw new IOException("Control unavailable.");
  if(deliver==null&&(!Interactive.DefaultDesktop()||!MonitorLease.Screens().Contains(screen)||App.Device(screen)!=device))
   throw new IOException("The interactive desktop changed.");
  int kind=data[1],value=BitConverter.ToInt16(data,6);
  if(kind==Commands.Release){Release();return;}
  if(kind==Commands.Down||kind==Commands.Up){
   bool up=kind==Commands.Up;
   if(!up&&deliver==null&&!KeyboardTarget()){Release();return;}
   if(up&&!keys.Contains(value))return;
   if(!up)keys.Add(value);
   Emit(Key(value,up));if(up)keys.Remove(value);return;
  }
  var p=Commands.Location(data,screen);
  if(deliver==null&&Own(WindowFromPoint(p))){Release();return;}
  var area=deliver==null?SystemInformation.VirtualScreen:screen;
  var move=new Input{flags=0xC001,x=(int)(((long)(p.X-area.Left)*65536+32768)/area.Width),y=(int)(((long)(p.Y-area.Top)*65536+32768)/area.Height)};
  if(kind==Commands.Move){Emit(move);return;}
  if(kind==Commands.Wheel){Emit(move,new Input{flags=0x800,data=value});return;}
  int flag=1<<(kind-1);bool releasing=(kind&1)==1;
  if(releasing&&!buttons.Contains(flag/2))return;
  if(!releasing)buttons.Add(flag);
  Emit(move,new Input{flags=(uint)flag});
  if(releasing)buttons.Remove(flag/2);
 }
 void Release(){
  foreach(int k in keys.ToArray())try{Emit(Key(k,true));}catch(IOException){}
  foreach(int f in buttons.ToArray())try{Emit(new Input{flags=(uint)(f*2)});}catch(IOException){}
  keys.Clear();buttons.Clear();
 }
 public void Dispose(){disposed=true;Release();}
}

// The owner can always see and end a live sharing session.
sealed class StopBar:Form {
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
 readonly Action stop;
 bool registered;
 protected override bool ShowWithoutActivation {get{return true;}}
 public StopBar(string who,Access mode,Rectangle monitor,Action stop){
  this.stop=stop;
  Font=new Font("Segoe UI",10,FontStyle.Bold);FormBorderStyle=FormBorderStyle.None;
  TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
  BackColor=Color.FromArgb(122,34,47);ForeColor=Color.White;
  Width=Math.Min(590,monitor.Width);Height=48;Left=monitor.Left+(monitor.Width-Width)/2;Top=monitor.Top;
  Controls.Add(new Label{Text=Device.Label(mode)+"  •  "+who+"   |   Ctrl+Shift+F10",TextAlign=ContentAlignment.MiddleCenter,AutoEllipsis=true,Dock=DockStyle.Fill});
  var end=new Button{Text="End session",Dock=DockStyle.Right,Width=132,FlatStyle=FlatStyle.Flat};
  end.Click+=delegate{stop();};Controls.Add(end);
  FormClosing+=delegate{stop();};
 }
 public void Start(){
  if(!(registered=RegisterHotKey(Handle,1,6,121)))throw new IOException("Ctrl+Shift+F10 is unavailable. Close the conflicting app first.");
  Show();
 }
 protected override void WndProc(ref Message m){if(m.Msg==0x312){stop();return;}base.WndProc(ref m);}
 protected override void Dispose(bool disposing){
  if(registered){UnregisterHotKey(Handle,1);registered=false;}
  base.Dispose(disposing);
 }
}
