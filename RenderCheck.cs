using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Windows.Forms;
class RenderCheck {
 static void Assert(bool ok,string what){if(!ok)throw new Exception(what);}
 static int Distance(Color a,Color b){return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);}
 static int Dpi(int dpi){
  using(var a=new Bitmap(1280,720,PixelFormat.Format32bppRgb))
  using(var b=new Bitmap(1280,720,PixelFormat.Format32bppRgb)){
   a.SetResolution(144,144);b.SetResolution(144,144);
   using(var g=Graphics.FromImage(a))g.Clear(Color.Navy);
   using(var g=Graphics.FromImage(b)){g.Clear(Color.Navy);g.FillRectangle(Brushes.Orange,384,256,128,64);}
   Bitmap target=new Bitmap(1280,720);target.SetResolution(dpi,dpi);
   try{
    Frames.Apply(ref target,Frames.Pack(a,Frames.Diff(null,a),Point.Empty));
    Frames.Apply(ref target,Frames.Pack(b,Frames.Diff(a,b),Point.Empty));
    int bad=0;
    for(int y=0;y<720;y+=7)for(int x=0;x<1280;x+=7)if(Distance(target.GetPixel(x,y),b.GetPixel(x,y))>12)bad++;
    Console.WriteLine("Canvas DPI {0}: {1} incorrect sample points",dpi,bad);
    return bad;
   }finally{target.Dispose();}
  }
 }
 static void Motion(int w,int h){
  Bitmap target=new Bitmap(w,h);target.SetResolution(192,192);
  using(var a=new Bitmap(w,h,PixelFormat.Format32bppRgb))
  using(var b=new Bitmap(w,h,PixelFormat.Format32bppRgb)){
   a.SetResolution(120,120);b.SetResolution(120,120);
   Bitmap last=null,current=a;int packets=0;long size=0;
   var timer=Stopwatch.StartNew();
   try{
    for(int i=0;i<120;i++){
     int x=(i*23)%(w-160),y=(i*17)%(h-128);
     using(var g=Graphics.FromImage(current)){
      g.Clear(Color.Navy);
      g.FillRectangle(Brushes.Orange,x,y,160,128);
      g.FillRectangle(Brushes.White,x+16,y+16,128,32);
      g.FillRectangle(i%2==0?Brushes.Lime:Brushes.Red,w-8,h-8,8,8);
     }
     var boxes=Frames.Diff(i%41==0?null:last,current);
     var msg=Frames.Pack(current,boxes,Point.Empty);
     size+=msg.Length;packets++;
     Frames.Apply(ref target,msg);
     for(int yy=0;yy<h;yy+=19)for(int xx=0;xx<w;xx+=23){
      var src=current.GetPixel(xx,yy);if(Distance(target.GetPixel(xx,yy),src)<28)continue;
      // Skip JPEG colour bleed immediately beside edges only.
      if(Math.Abs(xx-x)<=3||Math.Abs(xx-x-160)<=3||Math.Abs(yy-y)<=3||Math.Abs(yy-y-128)<=3||Math.Abs(xx-x-16)<=3||Math.Abs(xx-x-144)<=3||Math.Abs(yy-y-16)<=3||Math.Abs(yy-y-48)<=3||(xx>=w-12&&yy>=h-12))continue;
      throw new Exception("Stale region at "+xx+","+yy+" frame "+i);
     }
     Assert(Distance(current.GetPixel(w-1,h-1),target.GetPixel(w-1,h-1))<28,"Edge wrong");
     last=current;current=current==a?b:a;
    }
    Console.WriteLine("{0}x{1}: {2} moving frames, {3} bytes, {4} ms including sampling",w,h,packets,size,timer.ElapsedMilliseconds);
   }finally{target.Dispose();}
  }
 }
 static void CheckDirections(){
  CheckBuffers();
  CheckScroll();
  var fmt=PixelFormat.Format32bppRgb;
  using(var a=new Bitmap(509,303,fmt))using(var b=new Bitmap(509,303,fmt)){
   Bitmap last=null,next=a,target=null;
   var prev=new Point(-1,-1);var trail=Rectangle.Empty;
   try{
    int reused=0,lossless=0;
    for(int i=0;i<96;i++){
     int x=80+((i*7)%120),y=48+(i*3%49);
     if(i%24>=12)x=280-x;
     var pos=new Point(x,y);var rect=new Rectangle(pos,new Size(240,165));
     using(var g=Graphics.FromImage(next)){
      g.Clear(Color.Navy);
      g.FillRectangle(Brushes.Orange,rect);
      for(int k=0;k<7;k++)g.FillRectangle(Brushes.White,x+10+k,y+8+k*21,145,4);
     }
     Rectangle area=trail.IsEmpty?rect:Rectangle.Union(trail,rect);
     var msg=global::Motion.Encode(last,next,prev,pos,area,new Point(pos.X-prev.X,pos.Y-prev.Y));
     if(BitConverter.ToInt32(msg,16)<0)reused++;
     Rectangle changed;
     Frames.Apply(ref target,msg,out changed);
     Assert(!changed.IsEmpty,"Missing damage");
     // Compare a fresh pixel grid after every move, including vacated regions.
     for(int yy=4;yy<next.Height;yy+=9)for(int xx=5;xx<next.Width;xx+=11){
      int err=Math.Abs(target.GetPixel(xx,yy).G-next.GetPixel(xx,yy).G);
      Assert(err<65,"Incorrect motion copy at "+i);
     }
     prev=pos;trail=rect;last=next;next=next==a?b:a;
    }
    var edge=new Rectangle(477,271,32,32);
    var packet=Frames.Pack(last,new[]{edge},Point.Empty);
    if(BitConverter.ToInt32(packet,28)<0)lossless++;
    Assert(lossless==1&&reused>50,"Expected lossless patches and motion");
    Assert(!Frames.NeedsRefresh(Frames.Pack(last,new[]{edge,new Rectangle(0,0,32,32)},Point.Empty)),"Lossless refresh");
    Array.Resize(ref packet,packet.Length-1);
    try{Frames.Apply(ref target,packet);throw new Exception("Accepted truncated patch");}
    catch(System.IO.IOException){}
    Console.WriteLine("96 mixed direction frames, edge and truncation checks passed.");
   }finally{if(target!=null)target.Dispose();}
  }
 }
 static void CheckBuffers(){
  using(var a=new CaptureBuffer(513,303))using(var b=new CaptureBuffer(513,303))
  using(var expected=new Bitmap(513,303,PixelFormat.Format32bppRgb)){
   var all=new Rectangle(0,0,513,303);
   var prior=all;Bitmap last=null,next=a.Image;
   foreach(var rect in new[]{all,new Rectangle(50,45,70,31),new Rectangle(416,267,97,36),
                            new Rectangle(386,244,127,59),new Rectangle(0,10,513,16),new Rectangle(4,12,79,12)}){
    Assert(Duplication.Restore(next,last,prior,rect),"Region restore failed");
    using(var brush=new SolidBrush(Color.FromArgb(rect.X%256,rect.Y%256,rect.Width%256))){
     using(var g=Graphics.FromImage(next))g.FillRectangle(brush,rect);
     using(var g=Graphics.FromImage(expected))g.FillRectangle(brush,rect);
    }
    Assert(Frames.Diff(expected,next).Length==0,"Stale capture buffer after "+rect);
    prior=rect;last=next;next=next==a.Image?b.Image:a.Image;
   }
  }
 }
 static void CheckScroll(){
  using(var a=new Bitmap(387,225,PixelFormat.Format32bppRgb))
  using(var b=new Bitmap(387,225,PixelFormat.Format32bppRgb)){
   foreach(int dy in new[]{1,-1,17,-17,33,-33}){
    using(var g=Graphics.FromImage(a)){
     g.Clear(Color.White);
     for(int y=0;y<a.Height;y+=7)g.FillRectangle(Brushes.Navy,0,y,a.Width,1);
    }
    using(var g=Graphics.FromImage(b)){g.Clear(Color.Orange);g.DrawImageUnscaled(a,0,dy);}
    var packet=global::Motion.Encode(a,b,Point.Empty,Point.Empty,Rectangle.Empty,new Point(0,dy));
    Assert(BitConverter.ToInt32(packet,16)<0&&Frames.NeedsRefresh(packet),"Missing scroll copy "+dy);
    Bitmap target=a.Clone(new Rectangle(Point.Empty,a.Size),a.PixelFormat);
    try{
     Frames.Apply(ref target,packet);
     Assert(Frames.Diff(target,b).Length==0,"Scroll edge mismatch "+dy);
    }finally{target.Dispose();}
   }
  }
  Console.WriteLine("Alternating capture buffers and exact bidirectional scroll edges passed.");
 }
 static void Metrics(){
  var folder=Path.Combine(Path.GetTempPath(),"Connection-check-"+Guid.NewGuid().ToString("N"));
  var viewer=new Meter(null,true);
  var host=new Meter(null,false);
  string path=null;
  try{
   viewer.ToggleLog(folder);
   path=Directory.GetFiles(folder,"*.csv")[0];
   for(int i=0;i<10;i++){
    viewer.Data(8192,2);viewer.Painted(3);Thread.Sleep(100);
   }
   Assert(viewer.Tick("CPU"),"Sampling interval");
   host.Feedback(viewer.Reply(1,17));
   Assert(Math.Abs(viewer.StageA-2)<0.01&&Math.Abs(viewer.StageB-3)<0.01&&host.RemoteFps>0&&host.RemoteRam>0&&viewer.P95>=80,"Meter counters");
   viewer.ToggleLog();
   string[] rows=File.ReadAllLines(path);
   Assert(rows.Length==2&&rows[0].Split(',').Length==rows[1].Split(',').Length,"CSV schema");
   Console.WriteLine("Live counters, acknowledgement feedback and CSV checks passed.");
  }finally{
   if(path!=null)File.Delete(path);
   if(Directory.Exists(folder))Directory.Delete(folder);
  }
 }
 // Delay replies on a separate thread so the simulated transit time
 // does not stop the receiver decoding the next update.
 static void FeedbackTest(int capacity){
  const int count=50,delay=24;
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
  var endpoint=(IPEndPoint)listener.LocalEndpoint;
  var key=Link.Random(16);
  Exception error=null;
  var peer=new Thread(delegate(){
   try{
    using(var socket=new TcpClient()){
     socket.Connect(endpoint);socket.NoDelay=true;socket.ReceiveTimeout=5000;
     var client=new Link(socket.GetStream(),key,false);
     using(var times=new System.Collections.Concurrent.BlockingCollection<long>()){
      var reply=new Thread(delegate(){
       try{
        using(var timer=new Pacer()){
         int seq=0;
         foreach(long start in times.GetConsumingEnumerable()){
          timer.Wait(delay-(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);
          byte status=(byte)(seq==count?3:seq==count+1?2:1);
          client.Send(new byte[]{status,17});seq++;
         }
        }
       }catch(Exception e){error=e;}
      });
      reply.IsBackground=true;reply.Start();
      try{
       for(int i=0;i<count+3;i++){
        var data=client.Receive();
        Assert(BitConverter.ToInt32(data,0)==i,"Out of order update");
        times.Add(Stopwatch.GetTimestamp());
       }
      }finally{times.CompleteAdding();Assert(reply.Join(5000),"Reply thread stalled");}
     }
    }
   }catch(Exception e){error=e;}
  });
  peer.IsBackground=true;peer.Start();
  try{
   if(!listener.Server.Poll(5000000,SelectMode.SelectRead))throw new IOException("Loopback unavailable",error);
   using(var socket=listener.AcceptTcpClient())using(var timer=new Pacer()){
    socket.NoDelay=true;socket.ReceiveTimeout=5000;
    var host=new Link(socket.GetStream(),key,true);
    var queue=new FrameWindow(host,new Performance(),null,capacity);
    var clock=Stopwatch.StartNew();
    for(int i=0;i<count;i++){
     queue.BeforeCapture();
     double start=clock.Elapsed.TotalMilliseconds;
     queue.Send(BitConverter.GetBytes(i));
     timer.Wait(1000.0/60-(clock.Elapsed.TotalMilliseconds-start));
    }
    queue.Drain();
    Console.WriteLine("{0} outstanding, {1} ms simulated feedback delay: {2:F1} ordered updates/s",capacity,delay,count/clock.Elapsed.TotalSeconds);
    var large=new byte[65536];BitConverter.GetBytes(count).CopyTo(large,0);
    queue.Send(large);queue.BeforeCapture();
    Assert(queue.Paused,"Large update must wait for feedback");
    queue.Send(BitConverter.GetBytes(count+1));queue.Drain();
    Assert(!queue.Paused&&queue.Refresh,"Restore needs full image");
    queue.Send(BitConverter.GetBytes(count+2),true);queue.Drain();
    Assert(!queue.Refresh,"Refresh flag never reset");
   }
   Assert(peer.Join(5000),"Peer stalled");
   if(error!=null)throw error;
  }finally{listener.Stop();}
 }
 static void Live(bool gpu=false){
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
  var key=Link.Random(16);
  var ready=new AutoResetEvent(false);var done=new AutoResetEvent(false);
  Exception error=null;int ack=0;
  var server=new Thread(delegate(){
   try{
    using(var socket=listener.AcceptTcpClient())using(var image=new Bitmap(1280,720,PixelFormat.Format32bppRgb)){
     socket.NoDelay=true;socket.ReceiveTimeout=4000;
     var link=new Link(socket.GetStream(),key,true);
     using(var g=Graphics.FromImage(image))g.Clear(Color.Magenta);
     var packet=Frames.Pack(image,Frames.Diff(null,image),new Point(-1,-1));
     for(int i=0;i<5;i++){
      if(!ready.WaitOne(4000))throw new Exception("Viewer stalled");
      link.Send(packet);ack=link.Receive()[0];done.Set();
     }
    }
   }catch(Exception e){error=e;done.Set();}
  });server.IsBackground=true;server.Start();
  using(var client=new TcpClient()){
   client.Connect((IPEndPoint)listener.LocalEndpoint);client.ReceiveTimeout=4000;
   var link=new Link(client.GetStream(),key,false);
   using(var v=new Viewer(link,client,gpu)){
    v.Opacity=0;v.Show();Application.DoEvents();v.WindowState=FormWindowState.Normal;v.ClientSize=new Size(960,540);
    if(gpu)Console.WriteLine("Accelerated viewer: "+v.Text);
    Assert(v.HandleShortcut(Keys.F7)&&v.HandleShortcut(Keys.F7),"Overlay toggle failed");
    for(int i=0;i<5;i++){
     if(i==1)v.WindowState=FormWindowState.Minimized;
     if(i==2)v.WindowState=FormWindowState.Normal;
     if(gpu&&i==3)v.HandleShortcut(Keys.F6);
     if(i==3)v.HandleShortcut(Keys.F5);
     Application.DoEvents();ready.Set();
     var clock=Stopwatch.StartNew();
     while(!done.WaitOne(10)){Application.DoEvents();Assert(clock.ElapsedMilliseconds<5000,"Frame timed out");}
     if(error!=null)throw error;
     Assert(ack==new[]{1,3,2,2,1}[i],"Ack "+ack+" at step "+i);
     if(!gpu&&(i==0||i==2))using(var shot=new Bitmap(v.Width,v.Height)){
      v.DrawToBitmap(shot,new Rectangle(Point.Empty,v.Size));
      Assert(Distance(shot.GetPixel(shot.Width/2,shot.Height/2),Color.Magenta)<16,"Viewer paint failed");
     }
    }
    for(int i=0;i<100&&v.Visible;i++){Application.DoEvents();Thread.Sleep(10);}
    Assert(!v.Visible,"Viewer missed disconnect");
   }
  }
  server.Join(3000);listener.Stop();done.Dispose();ready.Dispose();
  Console.WriteLine("Encrypted viewer paint, pause, restore, F5 and disconnect passed.");
 }
 static void Gpu(){
  using(var win=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-5000,-5000),ClientSize=new Size(320,180)})
  using(var img=new Bitmap(1920,1080,PixelFormat.Format32bppRgb)){
   win.Show();Application.DoEvents();
   using(var g=Presenter.Open(win.Handle)){
    if(g==null){Console.WriteLine("GPU unavailable, using CPU fallback.");return;}
    Console.WriteLine("GPU: "+g.Name);
    foreach(var color in new[]{Color.Red,Color.Lime,Color.Blue}){
     using(var draw=Graphics.FromImage(img))draw.Clear(color);
     var sample=new byte[4];
     Assert(g.Draw(img,win.ClientRectangle,win.ClientSize,new Point(-1,-1),true,sample),"GPU failed");
     Assert(Distance(Color.FromArgb(sample[0],sample[1],sample[2]),color)<8,"Wrong GPU pixel");
    }
    using(var draw=Graphics.FromImage(img))draw.FillRectangle(Brushes.Red,918,496,96,96);
    byte[] pixel=new byte[4];
    Assert(g.Upload(img,new Rectangle(918,496,96,96))&&g.Present(img.Size,win.ClientRectangle,win.ClientSize,new Point(-1,-1),pixel),"Partial upload failed");
    Assert(pixel[0]>240&&pixel[1]<10&&pixel[2]<10,"Partial texture location incorrect");
    Console.WriteLine("1080p full and partial GPU RGB readback passed.");
   }
   win.Close();
  }
 }
 static void Controls(){
  foreach(var sz in new[]{new Size(1280,720),new Size(1920,1080),new Size(3840,2160),new Size(1366,768),new Size(1024,768)}){
   var r=Viewer.Fit(sz,new Size(1280,720),false);
   Assert(new Rectangle(Point.Empty,sz).Contains(r)&&Math.Abs(r.Width-r.Height*16.0/9)<2,"Fit failed");
   Assert(Viewer.Fit(sz,new Size(1920,1080),true).Width<r.Width,"Margin failed");
  }
  using(var v=new Viewer(null,null)){
   v.Opacity=0;v.Show();Application.DoEvents();
   Assert(v.MinimizeBox&&v.MaximizeBox&&v.ControlBox&&v.FormBorderStyle==FormBorderStyle.Sizable,"No viewer controls");
   v.HandleShortcut(Keys.F11);Application.DoEvents();Assert(v.FormBorderStyle==FormBorderStyle.None,"No fullscreen");
   v.HandleShortcut(Keys.Escape);Application.DoEvents();Assert(v.FormBorderStyle==FormBorderStyle.Sizable&&v.Visible,"Escape failed");
   v.HandleShortcut(Keys.F5);v.HandleShortcut(Keys.F8);v.HandleShortcut(Keys.Control|Keys.Q);
   Assert(v.Quit&&!v.Visible,"Quit failed");
  }
  Console.WriteLine("Window controls and 720p, 1080p, 4K, 1366x768, 4:3 fit passed.");
 }
 [STAThread] public static int Main(string[] args){if(args.Length>0){if(args[0]=="session"||args[0]=="dual")SessionCheck.Run(args[0]=="dual");else if(args[0]=="paint")PaintBench.Run();else Workload.Check(args[0]=="quick");return 0;}
  int bad=0;foreach(int i in new[]{96,120,144,192,240})bad+=Dpi(i);
  try{Home.Check();Motion(1280,720);Motion(1920,1080);CheckDirections();Controls();Metrics();FeedbackTest(1);FeedbackTest(2);Live();Gpu();Live(true);}catch(Exception e){Console.WriteLine(e);return 1;}return bad==0?0:1;
 }
}
