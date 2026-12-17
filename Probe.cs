using System;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Probe {
 const int port=48627;
 static IPAddress Local(string s){
  IPAddress ip=IPAddress.Parse(s);
  byte[] b=ip.GetAddressBytes();
  if(b.Length!=4 || !(b[0]==10 || b[0]==127 || (b[0]==192 && b[1]==168) || (b[0]==172 && b[1]>=16 && b[1]<=31) || (b[0]==169 && b[1]==254))) throw new Exception("Use a private or link-local IPv4 address.");
  return ip;
 }
 static void Network(string[] a){
  bool listen=a[0]=="listen";
  IPAddress peer=Local(a[2]);
  using(var u=new UdpClient(new IPEndPoint(Local(a[1]),listen?port:0))){
   u.Ttl=1;
   var endpoint=new IPEndPoint(peer,port);
   var clock=Stopwatch.StartNew();
   if(listen){
    Console.WriteLine("Listening for up to 60 seconds");
    u.Client.ReceiveTimeout=500;
    while(clock.ElapsedMilliseconds<60000){
     try{
      var sender=new IPEndPoint(IPAddress.Any,0);
      byte[] data=u.Receive(ref sender);
      if(sender.Address.Equals(peer) && data.Length==1200 && data[0]==76 && data[1]==68){
       u.Send(data,8,sender);
       if(data[2]==99) return;
      }
     }catch(SocketException e){if(e.SocketErrorCode!=SocketError.TimedOut)throw;}
    }
    throw new Exception("Listener expired before final packet.");
   }
   u.Connect(endpoint);
   var times=new System.Collections.Generic.List<double>();
   var packet=new byte[1200]; packet[0]=76;packet[1]=68;
   for(byte i=0;i<100;i++){
    packet[2]=i;
    clock.Restart(); u.Send(packet,packet.Length);
    while(clock.ElapsedMilliseconds<150){
     if(!u.Client.Poll(5000,SelectMode.SelectRead))continue;
     var r=u.Receive(ref endpoint);
     if(r.Length==8 && r[0]==76 && r[1]==68 && r[2]==i){times.Add(clock.Elapsed.TotalMilliseconds);break;}
    }
    System.Threading.Thread.Sleep(15);
   }
   times.Sort();
   if(times.Count==0)throw new Exception("No replies.");
   Console.WriteLine("Missing {0}/100, round trip median {1:F2} ms, p95 {2:F2} ms",100-times.Count,times[times.Count/2],times[(int)Math.Ceiling(times.Count*.95)-1]);
  }
 }
 static unsafe int Changed(byte* a,byte* b,int w,int h,int stride){
  int count=0;
  for(int y=0;y<h;y+=64)for(int x=0;x<w;x+=64){
   for(int j=y;j<Math.Min(y+64,h);j++){
    int p=j*stride+4*x;
    if(memcmp(a+p,b+p,new UIntPtr((uint)(4*Math.Min(64,w-x))))!=0){count++;break;}
   }
  }
  return count;
 }
 [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern unsafe int memcmp(byte* a,byte* b,UIntPtr size);
 static unsafe void Capture(){
  Rectangle rect=Screen.PrimaryScreen.Bounds;
  rect.Width=Math.Min(1280,rect.Width);rect.Height=Math.Min(720,rect.Height);
  int w=rect.Width,h=rect.Height;
  using(var a=new Bitmap(w,h,PixelFormat.Format32bppRgb))
  using(var b=new Bitmap(w,h,PixelFormat.Format32bppRgb)){
   Bitmap old=a,next=b;
   long dirty=0;double work=0;
   for(int i=0;i<=100;i++){
    var t=Stopwatch.StartNew();
    using(var g=Graphics.FromImage(next))g.CopyFromScreen(rect.Location,Point.Empty,rect.Size);
    if(i>0){
     var box=new Rectangle(0,0,w,h);
     var f=old.LockBits(box,ImageLockMode.ReadOnly,old.PixelFormat);
     var s=next.LockBits(box,ImageLockMode.ReadOnly,next.PixelFormat);
     try{dirty+=Changed((byte*)f.Scan0,(byte*)s.Scan0,w,h,f.Stride);}
     finally{old.UnlockBits(f);next.UnlockBits(s);}
     work+=t.Elapsed.TotalMilliseconds;
    }
    var swap=next;next=old;old=swap;
    System.Threading.Thread.Sleep(Math.Max(0,50-(int)t.ElapsedMilliseconds));
   }
   Console.WriteLine("{0}x{1} capture + compare {2:F2} ms/frame, changed tiles {3:F1}%",w,h,work/100,dirty/(double)(((w+63)/64)*((h+63)/64)));
  }
 }
 static unsafe int Main(string[] a){
  try{
   if(a.Length==1 && a[0]=="capture")Capture();
   else if(a.Length==1 && a[0]=="test"){
    byte[] x=new byte[65*65*4],y=new byte[x.Length];
    fixed(byte* p=x,q=y){
     if(Changed(p,q,65,65,260)!=0)throw new Exception("Static test failed");
     y[0]=1;y[y.Length-1]=1;
     if(Changed(p,q,65,65,260)!=2)throw new Exception("Edge test failed");
    }
    Console.WriteLine("Tile tests passed");
   }else if(a.Length==3 && (a[0]=="listen"||a[0]=="ping"))Network(a);
   else throw new Exception("Probe test | capture | listen LOCAL_IP PEER_IP | ping LOCAL_IP PEER_IP");
   return 0;
  }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
 }
}
