using System;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// Integration benchmark. Host and viewer share this process, so their
// CPU and working set include both endpoints and the test pattern.
static class SessionCheck {
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 static void Verify(bool ok,string error){if(!ok)throw new Exception(error);}
 public static void Run(bool dual){
  SetProcessDpiAwarenessContext(new IntPtr(-4));
  var initial=MonitorLease.Screens();
  Verify(initial.Length==1,"Disconnect extra screens before running this test.");
  using(var first=new MonitorLease()){
   var right=App.Place(App.Small(first.Start(),1920),1);
   using(var marker=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,
    Bounds=new Rectangle(right.X+60,right.Y+60,420,380),BackColor=Color.MediumSeaGreen,TopMost=true}){
    marker.Show();Application.DoEvents();
    using(var font=new Font("Consolas",15)){
     marker.Paint+=delegate(object o,PaintEventArgs e){
      for(int i=0;i<12;i++)e.Graphics.DrawString("Connection test   "+i,font,Brushes.White,12,24*i+8);
     };
     marker.Refresh();
     Test(right,marker,dual);
    }
   }
  }
  Thread.Sleep(1400);
  Verify(MonitorLease.Screens().Length==1,"Display cleanup failed");
 }
 static void Second(Rectangle left,IPEndPoint address){
  var listener=new TcpListener(address);
  listener.Start();
  var key=Link.Random(16);
  Exception failure=null;int count=0;
  var thread=new Thread(delegate(){
   try{
    using(var c=new TcpClient()){
     c.NoDelay=true;c.ReceiveTimeout=10000;
     c.Connect(address);
     var peer=new Link(c.GetStream(),key,false);Bitmap frame=null;
     try{
      while(true){
       var packet=peer.Receive();
       Frames.Apply(ref frame,packet);
       var pixel=frame.GetPixel(140,140);
       if(pixel.B>200&&pixel.R>200&&pixel.G<60)count++;
       peer.Send(new byte[]{1,17});
      }
     }catch(System.IO.EndOfStreamException){}finally{if(frame!=null)frame.Dispose();}
    }
   }catch(Exception ex){failure=ex;}
  });
  thread.IsBackground=true;thread.Start();
  using(var socket=listener.AcceptTcpClient()){
   listener.Stop();socket.NoDelay=true;socket.ReceiveTimeout=5000;
   var channel=new Link(socket.GetStream(),key,true);
   using(var marker=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,
    Bounds=new Rectangle(left.Left+20,left.Top+20,320,320),BackColor=Color.Magenta,TopMost=true}){
    marker.Show();Application.DoEvents();Thread.Sleep(400);
    App.StreamDesktop(channel,left,100,1920,delegate(int i){marker.Left=left.Left+20+i;Application.DoEvents();},true);
   }
  }
  Verify(thread.Join(3000)&&failure==null&&count>=5,"Second stream failed "+failure);
  Console.WriteLine("Second stream distinct marker in "+count+" decoded frames.");
 }
 static void Test(Rectangle right,Form marker,bool dual){
  var key=Link.Random(16);
  var listener=new TcpListener(IPAddress.Loopback,0);
  listener.Start();
  var address=(IPEndPoint)listener.LocalEndpoint;
  var stop=new ManualResetEventSlim();
  Exception error=null;
  Meter host=null;
  var sender=new Thread(delegate(){
   try{
    using(var c=listener.AcceptTcpClient()){
     listener.Stop();c.NoDelay=true;c.ReceiveTimeout=10000;
     var l=new Link(c.GetStream(),key,true);host=new Meter(c,false);
     App.StreamDesktop(l,right,0,1920,null,true,host,()=>stop.IsSet);
    }
   }catch(Exception ex){if(!stop.IsSet)error=ex;}
  });sender.IsBackground=true;sender.Start();
  using(var client=new TcpClient()){
   client.NoDelay=true;client.ReceiveTimeout=12000;client.Connect(address);
   var link=new Link(client.GetStream(),key,false);
   using(var view=new Viewer(link,client,true))using(var timer=new Pacer()){
    view.Show();Application.DoEvents();
    view.WindowState=FormWindowState.Normal;view.Bounds=new Rectangle(50,50,1050,650);
    var watch=Stopwatch.StartNew();
    int printed=0;
    double next=0,peak=0;
    MonitorLease second=null;
    Thread concurrent=null;
    if(dual){
     concurrent=new Thread(delegate(){
      try{
       Thread.Sleep(1800);
       using(var other=new MonitorLease()){
        second=other;
        var left=App.Place(App.Small(other.Start(),1920),2);
        Verify(left.Right==0&&left!=right,"Second monitor layout");
        Console.WriteLine("Concurrent left and right displays verified");
        Second(left,address);
       }
      }catch(Exception ex){error=ex;}
     });concurrent.Start();
    }
    while(watch.Elapsed.TotalSeconds<(dual?15:7)&&view.Visible&&error==null){
     double ms=watch.Elapsed.TotalMilliseconds;
     if(ms>=next){
      int x=(int)(ms*.45)%2400;
      marker.Left=right.Left+55+(x>1200?2400-x:x);
      next+=1000.0/60;if(next<ms)next=ms+1000.0/60;
     }
     Application.DoEvents();
     if(ms>(printed+1)*1000+180){
      printed++;
      Console.WriteLine("Host "+host.Text.Replace("\n","  "));
      Console.WriteLine("Viewer "+view.meter.Text.Replace("\n","  "));
      peak=Math.Max(peak,view.meter.Fps);
     }
     timer.Wait(1);
    }
    stop.Set();
    if(!sender.Join(2500))client.Close();
    view.Close();Application.DoEvents();
    if(concurrent!=null)concurrent.Join();
    if(error!=null)throw error;
    Verify(peak>0&&host.RemoteFps>0&&view.meter.Ram>0,"Missing live measurements");
    if(dual)Verify(second!=null&&watch.Elapsed.TotalSeconds>=10,"First viewer stopped");
   }
  }
 }
}
