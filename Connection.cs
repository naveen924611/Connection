using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
[assembly:System.Reflection.AssemblyVersion("2.0.0.0")]
[assembly:System.Reflection.AssemblyProduct("Connection")]

class MonitorLease:IDisposable {
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,EntryPoint="CM_Get_Device_Interface_ListW")]
 static extern int List(ref Guid g,string id,[Out] char[] buffer,int n,int flags);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern SafeFileHandle CreateFile(string path,uint access,int share,IntPtr sa,int mode,int flags,IntPtr template);
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern bool DeviceIoControl(SafeFileHandle h,int code,byte[] input,int length,out int output,int size,out int used,IntPtr ov);
 SafeFileHandle h; int index=-1; System.Threading.Timer timer;
 int Call(int code){
  byte[] b=new byte[32]; if(code==0x22a008){b[0]=(byte)(index>>8);b[1]=(byte)index;}
  int result,n;
  if(!DeviceIoControl(h,code,b,32,out result,4,out n,IntPtr.Zero))throw new System.ComponentModel.Win32Exception();
  return result;
 }
 [DllImport("user32.dll")] static extern int SetDisplayConfig(int a,IntPtr b,int c,IntPtr d,uint flags);
 delegate bool Callback(IntPtr m,IntPtr dc,ref Rect r,IntPtr data);
 [StructLayout(LayoutKind.Sequential)] struct Rect {public int l,t,r,b;}
 [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,Callback cb,IntPtr data);
 public static Rectangle[] Screens(){
  var screens=new System.Collections.Generic.List<Rectangle>();
  EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr m,IntPtr dc,ref Rect r,IntPtr p){screens.Add(Rectangle.FromLTRB(r.l,r.t,r.r,r.b));return true;},IntPtr.Zero);
  return screens.ToArray();
 }
 public Rectangle Start(){
  var before=Screens();
  var original=before.Select(App.Device).ToArray();
  var guid=new Guid("00b41627-04c4-429e-a26e-0265cf50c8fa");
  char[] buf=new char[4096];
  if(List(ref guid,null,buf,buf.Length,0)!=0||buf[0]==0)throw new Exception("No active Parsec Virtual Display Adapter. Use this PC as receiver.");
  h=CreateFile(new string(buf).Split('\0')[0],0xc0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
  if(h.IsInvalid)throw new System.ComponentModel.Win32Exception();
  index=Call(0x22e004);
  Console.WriteLine("Monitor lease "+index);if(index<0)throw new Exception("Virtual display unavailable");
  timer=new System.Threading.Timer(delegate{lock(this){if(index>=0)try{Call(0x22a00c);}catch{}}},null,0,90);
  for(int i=0;i<60;i++){
   Thread.Sleep(200);
   var now=Screens();
   if(now.Length==before.Length+1 && before.All(x=>now.Contains(x))){
    var added=now.Single(x=>!before.Contains(x));
    if(!added.Contains(Point.Empty)&&!original.Contains(App.Device(added))){
     ScreenCapture.LayoutChanged();return added;
    }
   }
   if(i==10&&now.Length==before.Length&&before.Length==1)
    Console.WriteLine("Extend result "+SetDisplayConfig(0,IntPtr.Zero,0,IntPtr.Zero,0x84));
   if(i==25)Console.WriteLine("After extend "+string.Join(" ",now.Select(x=>App.Device(x)+x)));
  }
  throw new Exception("No new extended screen detected. Check Windows display settings.");
 }
 public void Dispose(){lock(this){
  if(timer!=null)timer.Dispose();
  try{if(index>=0){Call(0x22a008);ScreenCapture.LayoutChanged();}}finally{index=-1;if(h!=null)h.Dispose();}
 }}
}
class Link {
 BinaryReader r; BinaryWriter w; byte[] enc,mac; long sent,received; byte role;
 public bool HasReply {get{var s=r.BaseStream as NetworkStream;return s!=null&&s.DataAvailable;}}
 public static byte[] Random(int n){var b=new byte[n];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);return b;}
 public Link(Stream stream,byte[] key,bool host){
  r=new BinaryReader(stream);w=new BinaryWriter(stream);role=(byte)(host?1:2);
  byte[] a=Random(16);w.Write(a);byte[] b=Read(16);
  using(var k=new HMACSHA512(key)){
   var material=k.ComputeHash(host?a.Concat(b).ToArray():b.Concat(a).ToArray());
   enc=material.Take(32).ToArray();mac=material.Skip(32).ToArray();
  }
  Send(new byte[]{1});if(Receive().Length!=1)throw new IOException();
 }
 byte[] Read(int n){var b=r.ReadBytes(n);if(b.Length!=n)throw new EndOfStreamException();return b;}
 public void Send(byte[] data){lock(w)WritePacket(data);}
 void WritePacket(byte[] data){
  using(var aes=Aes.Create())using(var hash=new HMACSHA256(mac)){
   aes.Key=enc;
   byte[] c;
   using(var cipher=aes.CreateEncryptor())c=cipher.TransformFinalBlock(data,0,data.Length);
   int length=25+c.Length;
   var msg=new byte[4+length+32];
   BitConverter.GetBytes(length).CopyTo(msg,0);msg[4]=role;BitConverter.GetBytes(sent++).CopyTo(msg,5);
   aes.IV.CopyTo(msg,13);c.CopyTo(msg,29);
   hash.ComputeHash(msg,4,length).CopyTo(msg,4+length);
   w.Write(msg);
  }
 }
 public byte[] Receive(int max=12000000){
  int n=r.ReadInt32();if(n<41||n>max)throw new IOException("Invalid packet");
  var m=Read(n);var tag=Read(32);
  using(var hash=new HMACSHA256(mac))using(var aes=Aes.Create()){
   byte[] expected=hash.ComputeHash(m);int bad=0;for(int i=0;i<32;i++)bad|=tag[i]^expected[i];
   if(bad!=0||m[0]!=3-role||BitConverter.ToInt64(m,1)!=received++)throw new IOException("Pairing or verification failed");
   aes.Key=enc;aes.IV=m.Skip(9).Take(16).ToArray();
   using(var cipher=aes.CreateDecryptor())return cipher.TransformFinalBlock(m,25,n-25);
  }
 }
}

// Ordered deltas cannot be discarded. Permit one more small update while
// its predecessor travels, but wait BEFORE capturing again when full.
// This keeps a congested connection from building a queue of stale images.
sealed class FrameWindow {
 readonly Link link;
 readonly Performance pace;
 readonly Meter meter;
 readonly int capacity;
 readonly Action<byte[]> input;
 readonly Stopwatch age=new Stopwatch();
 int pending;
 bool large;
 public bool Paused {get;private set;}
 public bool Refresh {get;private set;}
 public FrameWindow(Link link,Performance pace,Meter meter,int capacity=2,Action<byte[]> input=null){
  this.input=input;
  if(capacity!=1&&capacity!=2)throw new ArgumentOutOfRangeException("capacity");
  this.link=link;this.pace=pace;this.meter=meter;this.capacity=capacity;
 }
 void Read(){
  var a=link.Receive(256);
  if(input!=null&&a.Length==8&&a[0]==4){input(a);return;}
  if(pending==0)throw new IOException("Unexpected reply");
  if(a.Length<1||(a.Length>2&&a.Length!=7)||a[0]<1||a[0]>3)throw new IOException("Invalid display acknowledgement");
  if(a.Length>=2)pace.Feedback(a[1]);
  if(meter!=null)meter.Feedback(a);
  pending--;
  Paused=a[0]==3;
  if(a[0]!=1)Refresh=true;
 }
 public void BeforeCapture(){
  while(pending>0&&(pending>=capacity||large||Paused||age.ElapsedMilliseconds>=80))Read();
  for(int i=0;i<64&&(pending>0||input!=null)&&link.HasReply;i++)Read();
 }
 public void Drain(){while(pending>0)Read();}
 public void Send(byte[] packet,bool full=false){
  if(pending>=capacity)throw new InvalidOperationException("Display queue full");
  age.Restart();
  link.Send(packet);
  pending++;
  large=packet.Length>=65536;
  if(full)Refresh=false;
 }
}

class Frames {
 [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)] static extern unsafe int memcmp(byte* a,byte* b,UIntPtr n);
 [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
 [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
 [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
 [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dest,int x,int y,int w,int h,IntPtr src,int sx,int sy,int sw,int sh,int op);
 public static void Capture(Bitmap b,Rectangle rect){
  using(var g=Graphics.FromImage(b)){
   var dest=g.GetHdc();var src=GetDC(IntPtr.Zero);
   try{SetStretchBltMode(dest,3);if(!StretchBlt(dest,0,0,b.Width,b.Height,src,rect.X,rect.Y,rect.Width,rect.Height,0x00CC0020))throw new IOException("Desktop capture failed");}
   finally{ReleaseDC(IntPtr.Zero,src);g.ReleaseHdc(dest);}
  }
 }
 public static unsafe Rectangle[] Diff(Bitmap prev,Bitmap next){
  var all=new Rectangle(Point.Empty,next.Size);
  if(prev==next)return new Rectangle[0];if(prev==null)return new[]{all};
  var a=prev.LockBits(all,ImageLockMode.ReadOnly,prev.PixelFormat);
  var b=next.LockBits(all,ImageLockMode.ReadOnly,next.PixelFormat);
  var boxes=new System.Collections.Generic.List<Rectangle>();int area=0;
  try{
   for(int y=0;y<all.Height;y+=64){
    int end=Math.Min(all.Height,y+64);
    int start=-1;
    for(int x=0;x<all.Width;x+=64){
     int right=Math.Min(x+64,all.Width);bool dirty=false;
     for(int j=y;j<end;j++){
      if(memcmp((byte*)a.Scan0+a.Stride*j+x*4,(byte*)b.Scan0+b.Stride*j+x*4,new UIntPtr((uint)(right-x)*4))!=0){dirty=true;break;}
     }
     if(dirty&&start<0)start=x;
     if(start>=0&&(!dirty||right==all.Width)){
      var box=Rectangle.FromLTRB(start,y,dirty?right:x,end);
      area+=box.Width*box.Height;boxes.Add(box);start=-1;
     }
    }
   }
  }finally{prev.UnlockBits(a);next.UnlockBits(b);}
  return boxes.Count>16||area>all.Width*all.Height/3?new[]{all}:boxes.ToArray();
 }
 public static byte[] Pack(Bitmap b,Rectangle[] boxes,Point p,System.Collections.Generic.List<Rectangle> moves=null,int dx=0,int dy=0){
  using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
   w.Write(b.Width);w.Write(b.Height);w.Write(p.X);w.Write(p.Y);
   if(moves!=null){
    w.Write(-moves.Count);w.Write(dx);w.Write(dy);
    foreach(var m in moves){w.Write((ushort)m.X);w.Write((ushort)m.Y);w.Write((ushort)m.Width);w.Write((ushort)m.Height);}
   }
   w.Write(boxes.Length);
   foreach(var rect in boxes){
    w.Write(rect.X);w.Write(rect.Y);
    if(PatchCodec.Write(w,b,rect))continue;
    using(var patch=b.Clone(rect,PixelFormat.Format24bppRgb))using(var buf=new MemoryStream()){
     patch.Save(buf,rect.Width*rect.Height<4096?ImageFormat.Png:ImageFormat.Jpeg);
     w.Write((int)buf.Length);w.Write(buf.GetBuffer(),0,(int)buf.Length);
    }
   }
   return ms.ToArray();
  }
 }
 // Sender-only inspection of packets produced by Pack. A negative patch
 // length denotes a lossless XPRESS block with a four-byte size field.
 internal static bool NeedsRefresh(byte[] packet){
  int count=BitConverter.ToInt32(packet,16);
  if(count<0)return true;
  int at=20;
  for(int i=0;i<count;i++){
   int n=BitConverter.ToInt32(packet,at+8);
   if(n>=0)return true;
   at+=16-n;
  }
  return false;
 }
 public static Point Apply(ref Bitmap canvas,byte[] bytes){
  Rectangle ignored;return Apply(ref canvas,bytes,out ignored);
 }
 public static void AddDamage(ref Rectangle damage,Rectangle box){
  damage=damage.IsEmpty?box:Rectangle.Union(damage,box);
 }
 public static Point Apply(ref Bitmap canvas,byte[] bytes,out Rectangle damage){
  damage=Rectangle.Empty;
  using(var r=new BinaryReader(new MemoryStream(bytes))){
   int w=r.ReadInt32(),h=r.ReadInt32();var p=new Point(r.ReadInt32(),r.ReadInt32());int n=r.ReadInt32();
   if(w<1||h<1||w>1920||h>1080||n< -512||n>40)throw new IOException("Invalid frame");
   if(canvas==null)canvas=new Bitmap(w,h,PixelFormat.Format32bppRgb);
   if(canvas.Width!=w||canvas.Height!=h)throw new IOException("Frame dimensions changed");if(n<0){Motion.Apply(canvas,r,-n,ref damage);n=r.ReadInt32();if(n<0||n>40)throw new IOException("Invalid patch count");}
   if(n==0)return p;
   for(int i=0;i<n;i++){
    int x=r.ReadInt32(),y=r.ReadInt32(),len=r.ReadInt32();
    if(len<0){AddDamage(ref damage,PatchCodec.Read(r,bytes,canvas,x,y,-len));continue;}
    if(len<1||len>r.BaseStream.Length-r.BaseStream.Position)throw new IOException();
    int pos=(int)r.BaseStream.Position;r.BaseStream.Position+=len;
    using(var s=new MemoryStream(bytes,pos,len,false))using(var patch=new Bitmap(s))using(var g=Graphics.FromImage(canvas)){
     if(x<0||y<0||patch.Width>w-x||patch.Height>h-y)throw new IOException();
     AddDamage(ref damage,new Rectangle(x,y,patch.Width,patch.Height));
     // Copy by pixel count. DrawImageUnscaled changes patch size across DPI settings.
     g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
     g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
     g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
     g.DrawImage(patch,new Rectangle(x,y,patch.Width,patch.Height),0,0,patch.Width,patch.Height,GraphicsUnit.Pixel);
    }
   }
   return p;
  }
 }
}
class App {
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p,int flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,[In,Out] byte[] info);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev,int mode,[In,Out] byte[] dm);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev,byte[] dm,IntPtr hwnd,int flags,IntPtr param);
 internal static string Device(Rectangle r){
  byte[] info=new byte[104];info[0]=104;
  if(!GetMonitorInfo(MonitorFromPoint(new Point(r.X+r.Width/2,r.Y+r.Height/2),0),info))throw new IOException("Display disappeared");
  return System.Text.Encoding.Unicode.GetString(info,40,64).TrimEnd((char)0);
 }
 public static readonly object LayoutLock=new object();
 public static Rectangle Place(Rectangle rect,int side){
  if(side==0)return rect;
  var others=MonitorLease.Screens().Where(x=>x!=rect).ToArray();
  if(!others.Any()||rect.Contains(Point.Empty))throw new IOException("Cannot move primary screen.");
  var primary=others.First(x=>x.Contains(Point.Empty));
  Rectangle desired=new Rectangle(primary.Location,rect.Size);
  if(side==1)desired.X=primary.Right;
  if(side==2)desired.X=primary.Left-rect.Width;
  if(side==3)desired.Y=primary.Top-rect.Height;
  if(side==4)desired.Y=primary.Bottom;
  foreach(var other in others)if(other.IntersectsWith(desired))
    throw new IOException("That side is occupied. Choose another side or Windows layout.");
  if(desired==rect)return rect;
  string dev=Device(rect);byte[] dm=new byte[220];dm[68]=220;
  if(!EnumDisplaySettings(dev,-1,dm))throw new IOException("Cannot read display mode");
  BitConverter.GetBytes(0x20).CopyTo(dm,72);
  BitConverter.GetBytes(desired.X).CopyTo(dm,76);BitConverter.GetBytes(desired.Y).CopyTo(dm,80);
  if(ChangeDisplaySettingsEx(dev,dm,IntPtr.Zero,0,IntPtr.Zero)!=0)throw new IOException("Windows rejected screen position.");
  for(int i=0;i<20;i++){
   Thread.Sleep(100);
   if(MonitorLease.Screens().Contains(desired)&&Device(desired)==dev){ScreenCapture.LayoutChanged();return desired;}
  }
  throw new IOException("Position unavailable. Choose Windows layout.");
 }
 public static Rectangle Small(Rectangle r,int target=1280){
  string dev=Device(r);Thread.Sleep(1500);
  if(!MonitorLease.Screens().Contains(r)||r.Contains(Point.Empty)||Device(r)!=dev)throw new IOException("Virtual display moved during setup.");
  byte[] dm=new byte[220];dm[68]=220;
  if(EnumDisplaySettings(dev,-1,dm)&&(r.Width!=target||r.Height!=target*9/16)){
   BitConverter.GetBytes(0x180000).CopyTo(dm,72);
   BitConverter.GetBytes(target).CopyTo(dm,172);BitConverter.GetBytes(target*9/16).CopyTo(dm,176);
   if(ChangeDisplaySettingsEx(dev,dm,IntPtr.Zero,0,IntPtr.Zero)==0)Thread.Sleep(1800);
  }
  for(int i=0;i<15;i++){
   foreach(var screen in MonitorLease.Screens())if(Device(screen)==dev)return screen;
   Thread.Sleep(150);
  }
  Console.WriteLine("Lost "+dev+" present "+string.Join(" ",MonitorLease.Screens().Select(z=>Device(z)+z)));
  throw new IOException("Virtual display disappeared during mode change. Reconnect.");
 }

 public static void StreamDesktop(Link link,Rectangle rect,int limit,int target=1280,Action<int> animate=null,bool accelerate=true,Meter meter=null,Func<bool> cancelled=null,Action<byte[]> input=null){
  string dev=Device(rect); Console.WriteLine("Extended display "+dev+" "+rect+" | Esc stops");
  double scale=Math.Min(1,Math.Min((double)target/rect.Width,target*9.0/16/rect.Height));
  int width=(int)(rect.Width*scale),height=(int)(rect.Height*scale);
  using(var pacer=new Pacer())
  using(var session=new ScreenCapture(dev,rect,accelerate&&rect.Width==width&&rect.Height==height))
  using(var ca=new CaptureBuffer(width,height))
  using(var cb=new CaptureBuffer(width,height)){
   bool dxgi=session.Device!=null;
   Console.WriteLine(dxgi?"DXGI capture":"CPU capture");
   var a=ca.Image;var b=cb.Image;
   double capture=0,encode=0,ackTime=0,loop=0;long wire=0;
   var pace=new Performance();
   Bitmap last=null,current=a;
   Point previous=new Point(-1,-1);
   var idle=Stopwatch.StartNew();var refresh=Stopwatch.StartNew();
   var window=new FrameWindow(link,pace,meter,2,input);
   bool partial=false,force=false;
   int delay=pace.Local;
   for(int i=0;(cancelled==null||!cancelled())&&(limit==0||i<limit);i++){
    var t=Stopwatch.StartNew();
    window.BeforeCapture();
    ackTime+=t.Elapsed.TotalMilliseconds;
    if(window.Paused){
     window.Send(Frames.Pack(current,new Rectangle[0],previous));
     window.Drain();
     if(window.Paused){if(meter!=null)meter.Tick("Paused");Thread.Sleep(100);continue;}
    }
    if(cancelled!=null&&cancelled())break;
    if(window.Refresh)force=true;
    t.Restart();
    if(!MonitorLease.Screens().Contains(rect)||Device(rect)!=dev)throw new IOException("Display changed");
    if(animate!=null)animate(i);
    var step=Stopwatch.StartNew();
    bool restart=session.Retry();
    var hardware=session.Device;
    dxgi=hardware!=null;
    if(restart)force=true;
    bool pointing=rect.Contains(Cursor.Position);
    int fresh=dxgi?hardware.Read(current,restart?null:last,pointing?8u:idle.ElapsedMilliseconds>180?20u:14u):-1;
    if(fresh<0){
     if(dxgi){session.Lost();dxgi=false;force=true;Console.WriteLine("Using CPU fallback");}
     (current==a?ca:cb).Grab(rect);
    }
    pace.Accelerated=dxgi;
    Bitmap captured=fresh==0?last:current;
    double captureMs=step.Elapsed.TotalMilliseconds;capture+=captureMs;step.Restart();
    Point mouse=Cursor.Position;
    var p=rect.Contains(mouse)?new Point((int)((mouse.X-rect.X)*scale),(int)((mouse.Y-rect.Y)*scale)):new Point(-1,-1);
    // A clock or caret should not trigger a full-screen JPEG every five
    // seconds. Only moves and lossy patches can propagate JPEG error.
    bool full=last==null||force||(partial&&refresh.ElapsedMilliseconds>=5000&&
     (idle.ElapsedMilliseconds>=200||refresh.ElapsedMilliseconds>=30000));
    byte[] packet=!full&&fresh==0?Frames.Pack(captured,new Rectangle[0],p):Motion.Encode(full?null:last,captured,previous,p,dxgi?hardware.Damage:Rectangle.Empty,dxgi?hardware.Delta:Point.Empty);
    double encodeMs=step.Elapsed.TotalMilliseconds;encode+=encodeMs;
    force=false;
    bool pixels=BitConverter.ToInt32(packet,16)!=0;
    if(pixels||p!=previous||idle.ElapsedMilliseconds>=750){
     if(!MonitorLease.Screens().Contains(rect)||Device(rect)!=dev)throw new IOException("Display changed");
     if(meter!=null){meter.Data(packet.Length,captureMs,encodeMs);if(pixels)meter.Frame();}
     if(cancelled!=null&&cancelled())break;
     wire+=packet.Length;window.Send(packet,full);previous=p;idle.Restart();
     if(full){partial=false;refresh.Restart();}
     else if(pixels&&!partial)partial=Frames.NeedsRefresh(packet);
     // DXGI spends part of capture waiting on the monitor. Do not
     // charge that wait against the available work budget a second time.
     double busy=t.Elapsed.TotalMilliseconds-(dxgi?Math.Min(14,Math.Max(0,captureMs-3)):0);
     delay=pace.Interval(busy);
    }else if(!dxgi&&idle.ElapsedMilliseconds>220)delay=Math.Max(pace.Local,Math.Min(pointing?33:65,delay+8));
    if(fresh!=0){last=current;current=current==a?b:a;}
    loop+=t.Elapsed.TotalMilliseconds;
    if(meter!=null)meter.Tick(height+"p "+(dxgi?"GPU":"CPU"));
    // DXGI waits for a real frame. A short lead avoids skipping a refresh
    // when a timer wakes a little late. Keep load and remote limits intact.
    int lead=dxgi&&delay<=17?6:0;
    pacer.Wait(delay-lead-t.Elapsed.TotalMilliseconds);
   }
   if(cancelled==null||!cancelled())window.Drain();
   if(limit>0)Console.WriteLine("Capture {0:F2} encode {1:F2} ACK {2:F2} total work {3:F2} ms/frame. Payload {4} bytes. Target {5}ms",capture/limit,encode/limit,ackTime/limit,loop/limit,wire,pace.Local);
  }
 }
 static void LayoutTest(){
  var initial=MonitorLease.Screens();
  if(initial.Length!=1)throw new Exception("Layout check requires one physical display.");
  using(var first=new MonitorLease()){
   var right=Small(first.Start(),1920);
   foreach(int side in new[]{2,3,4,1}){
    right=Place(right,side);
    Console.WriteLine("Position "+side+" "+right);
   }
   using(var second=new MonitorLease()){
    var left=Place(Small(second.Start(),1920),2);
    Console.WriteLine("Two extra screens: "+left+" "+right);
    if(!MonitorLease.Screens().Contains(right)||Device(right)==Device(left))throw new IOException("Wrong display assignment");
   }
   Thread.Sleep(1000);
   if(!MonitorLease.Screens().Contains(right))throw new IOException("First monitor lost");
  }
  Thread.Sleep(1400);
  if(!MonitorLease.Screens().SequenceEqual(initial))throw new IOException("Layout did not restore.");
  Console.WriteLine("Display layout restored.");
 }
 public static IPAddress Local(string s){
  IPAddress ip=IPAddress.Parse(s);var b=ip.GetAddressBytes();
  if(b.Length!=4||!(b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==169&&b[1]==254))throw new Exception("Use private IPv4 on the Wi-Fi link");
  return ip;
 }
 static void Test(bool display,int target,bool gpu){
  var key=Link.Random(16);var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
  Exception error=null;int count=0;
  var receiver=new Thread(delegate(){
   try{using(var c=new TcpClient()){
    c.Connect((IPEndPoint)listener.LocalEndpoint);c.NoDelay=true;c.ReceiveTimeout=20000;
    var l=new Link(c.GetStream(),key,false);Bitmap canvas=null;
    try{while(true){var packet=l.Receive();var p=Frames.Apply(ref canvas,packet);count++;if(display&&count==1){if(canvas.Width!=target||canvas.Height!=target*9/16)throw new Exception("Unexpected resolution "+canvas.Size);var color=canvas.GetPixel(100,100);if(color.R<180||color.B<180||color.G>70)throw new Exception("Marker missing "+color);Console.WriteLine("Verified remote test marker "+canvas.Size);}if(!display&&count==2&&(canvas.GetPixel(128,64).R<240||p.X!=8))throw new Exception("Tile failure");l.Send(new byte[]{1});}}
    catch(EndOfStreamException){
     if(display&&canvas!=null){
      var end=canvas.GetPixel(790,160);
      if(end.R<180||end.B<180||end.G>70)throw new Exception("Final position mismatch");
     }
    }finally{if(canvas!=null)canvas.Dispose();}
   }}catch(Exception e){Console.WriteLine(e.Message);error=e;}
  });receiver.IsBackground=true;receiver.Start();
  using(var c=listener.AcceptTcpClient()){
   listener.Stop();c.NoDelay=true;c.ReceiveTimeout=10000;
   var l=new Link(c.GetStream(),key,true);
   if(display){using(var d=new MonitorLease()){var rect=Small(d.Start(),target);using(var marker=new Form()){marker.FormBorderStyle=FormBorderStyle.None;marker.StartPosition=FormStartPosition.Manual;marker.Bounds=new Rectangle(rect.X+60,rect.Y+60,300,300);marker.BackColor=Color.Magenta;marker.TopMost=true;marker.Show();Application.DoEvents();Thread.Sleep(1200);Application.DoEvents();Console.WriteLine(marker.Bounds);var watch=Stopwatch.StartNew();
    StreamDesktop(l,rect,75,target,delegate(int i){
     marker.Left=rect.X+60+Math.Min(i,68)*9;
     Application.DoEvents();
    },gpu);
    Console.WriteLine("Moving window: {0} decoded updates in {1:F2}s ({2:F1}/s)",count,watch.Elapsed.TotalSeconds,count/watch.Elapsed.TotalSeconds);}}}
   else using(var a=new Bitmap(129,65))using(var b=new Bitmap(129,65)){
    l.Send(Frames.Pack(a,Frames.Diff(null,a),Point.Empty));l.Receive();
    if(Frames.Diff(a,b).Length!=0)throw new Exception("Static failure");b.SetPixel(128,64,Color.Red);var diff=Frames.Diff(a,b);
    if(diff.Length!=1||diff[0].Width!=1||Frames.Diff(a,a).Length!=0)throw new Exception("Diff failed");
    l.Send(Frames.Pack(b,diff,new Point(8,5)));l.Receive();
   }
  }
  receiver.Join(3000);if(error!=null)throw error;if(count<(display?1:2))throw new Exception("Missing frames");
  Thread.Sleep(1000);Console.WriteLine("Passed, frames received "+count+", active displays "+MonitorLease.Screens().Length);
 }
 [STAThread] static int Main(string[] args){
  SetProcessDpiAwarenessContext(new IntPtr(-4));
  try{
   if(args.Length>0&&args[0]!="--tray"){if(args[0]=="--layout-test"){LayoutTest();return 0;}if(args[0]=="--pair-test"){Pair.Test();return 0;}if(args[0]=="--discovery-test"){Home.Check();return 0;}Test(args[0]=="--display-test",args.Contains("--1080p")?1920:1280,!args.Contains("--cpu"));return 0;}
   Application.EnableVisualStyles();
   bool first;
   using(var single=new Mutex(true,@"Local\Connection20-"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value,out first)){
    if(!first){if(args.Length==0)MessageBox.Show("Connection is already open. Use the Connection icon in the Windows tray.");return 0;}
    Application.Run(new Home(args.Length!=0));
   }
   return 0;
  }catch(Exception e){Console.Error.WriteLine(e);if(args.Length==0)MessageBox.Show(e.Message,"Connection");return 1;}
 }
}
