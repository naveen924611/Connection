using System;
using System.Net;
using System.Net.Sockets;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Security.Cryptography;

static class TwoChecks {
 static void Check(bool ok,string text){if(!ok)throw new Exception("2.0 check failed: "+text);}
 static string Id(ECDsaCng key){
  using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(key.Key.Export(CngKeyBlobFormat.EccPublicBlob))).Replace("-","");
 }
 static void Trial(Devices host,Devices client,ECDsaCng a,ECDsaCng b,Access mode,bool automatic,bool expectPrompt,bool allow,string expected=null,bool once=false){
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
  var ep=(IPEndPoint)listener.LocalEndpoint;
  var src=new Request{Hosting=true};var dst=new Request{Expected=expected??Id(a),Mode=mode,Automatic=automatic,Remember=true};
  string compare=null;bool prompt=false,received=false;Exception viewerError=null,hostError=null;
  var viewer=new Thread(delegate(){
   try{
    using(var c=new TcpClient()){
     c.Connect(ep);c.NoDelay=true;c.ReceiveTimeout=5000;
     var link=Pair.Connect(c.GetStream(),dst,client,s=>compare=s,null,b);
     Bitmap canvas=null;
     try{
      Frames.Apply(ref canvas,link.Receive());
      Check(canvas.GetPixel(31,19).R>190,"missing shared pixels");received=true;
      if(mode==Access.Control){
       link.Send(Commands.Make(Commands.Left,65535,0));
       link.Send(Commands.Make(Commands.Down,0,0,65));
       link.Send(Commands.Make(Commands.Release));
      }
      link.Send(new byte[]{1,17});
     }finally{if(canvas!=null)canvas.Dispose();}
    }
   }catch(Exception e){viewerError=e;}
  });viewer.IsBackground=true;viewer.Start();
  try{
   if(!listener.Server.Poll(6000000,SelectMode.SelectRead))throw new IOException("Loopback connection unavailable",viewerError);
   using(var socket=listener.AcceptTcpClient()){
    socket.NoDelay=true;socket.ReceiveTimeout=5000;
    try{
     var link=Pair.Connect(socket.GetStream(),src,host,null,r=>{prompt=true;if(once)r.Remember=false;return allow?Access.All:Access.None;},a);
     Check(src.Mode==mode&&src.Peer==Id(b)&&src.Saved!=once,"wrong peer or role");
     using(var image=new Bitmap(100,55,PixelFormat.Format32bppRgb)){
      using(var g=Graphics.FromImage(image))g.Clear(Color.Orange);
      var events=new List<RemoteInput.Input>();
      using(var input=new RemoteInput(new Rectangle(-1920,0,1920,1080),()=>true,data=>events.AddRange(data))){
       Action<byte[]> sink=mode==Access.Control?new Action<byte[]>(input.Apply):null;
       var window=new FrameWindow(link,new Performance(),null,2,sink);
       window.Send(Frames.Pack(image,Frames.Diff(null,image),Point.Empty));window.Drain();
       if(mode==Access.Control)Check(events.Count==5&&events[0].x>65000&&events[1].flags==2&&events[2].key==65&&events[3].keyFlags==2&&events[4].flags==4,"control delivery and release");
       else Check(events.Count==0,"unexpected input");
      }
     }
    }catch(IOException ex){hostError=ex;}
   }
  }finally{listener.Stop();}
  Check(viewer.Join(6000),"viewer timeout");
  Check(prompt==expectPrompt,"prompt "+mode+" "+hostError);
  if(allow){
   Check(dst.Saved!=once&&src.Code==dst.Code&&(automatic?compare==null:compare==src.Code)&&received&&hostError==null&&viewerError==null,"stream "+mode+" "+hostError+" "+viewerError);
  }else Check(!received&&hostError!=null&&viewerError!=null,"refusal");
 }
 public static void Pairing(){
  string root=Path.Combine(Path.GetTempPath(),"Connection20-"+Guid.NewGuid().ToString("N"));
  var ha=Path.Combine(root,"host");var cb=Path.Combine(root,"client");
  try{
   using(var a=new ECDsaCng(256))using(var b=new ECDsaCng(256))using(var c=new ECDsaCng(256)){
    var host=new Devices(ha);var client=new Devices(cb);
    Trial(host,client,a,b,Access.View,false,true,true,null,true);
    Check(host.All().Length==0&&client.All().Length==0,"one-time grant retained");
    Trial(host,client,a,b,Access.Extend,false,true,true);
    host.Change(Id(b),"TV",0,d=>{d.Grant=Access.All;d.Position=1;});
    client.Change(Id(a),"Laptop",0,d=>d.Auto=true);
    host=new Devices(ha);client=new Devices(cb);
    Check(host.Get(Id(b)).Position==1&&client.Get(Id(a)).Auto,"reload");
    for(int i=0;i<10;i++)Trial(host,client,a,b,Access.Extend,true,false,true);
    Trial(host,client,a,b,Access.View,false,false,true);
    Trial(host,client,a,b,Access.Control,false,false,true);
    Trial(host,client,c,b,Access.Extend,true,false,false,Id(a));
    Trial(host,client,a,c,Access.Control,false,true,false);
    host.Change(Id(b),"TV",0,d=>d.Paused=true);
    Trial(host,client,a,b,Access.Extend,true,false,false);
    host.Revoke(Id(b),Access.Extend);
    Trial(host,client,a,b,Access.Control,false,true,false);
    host.Change(Id(c),"Other",host.Revision,d=>d.Grant=Access.View);
    int revision=host.Revision;
    host.Revoke(Id(b));
    try{host.Change(Id(b),"TV",revision,d=>d.Grant=Access.All);throw new Exception("Stale decision accepted");}catch(IOException){}
    Trial(host,client,a,b,Access.Extend,true,false,false);
    Check(new Devices(ha).All().Single().Id==Id(c),"individual revocation");
    host.Revoke(null);Check(new Devices(ha).All().Length==0,"forget all");
   }
   var fit=Viewer.Fit(new Size(1000,1000),new Size(1920,1080),false);
   Check(Commands.Mouse(Commands.Move,Point.Empty,fit)==null,"letterbox click");
   var point=Commands.Location(Commands.Mouse(Commands.Move,new Point(fit.Right-1,fit.Bottom-1),fit),new Rectangle(-1920,-80,1920,1080));
   Check(point==new Point(-1,999)&&!Commands.Valid(new byte[7])&&!Commands.Valid(Commands.Make(99)),"mouse bounds");
   Check(Home.Backoff(1)==1&&Home.Backoff(10)==16,"backoff");
   Console.WriteLine("10 saved reconnects, shared frames, simulated keyboard/mouse, changed identity, pause, scoped and full revocation passed.");
  }finally{
   foreach(var d in new[]{ha,cb})if(Directory.Exists(d)){File.Delete(Path.Combine(d,"devices.dat"));Directory.Delete(d);}
   if(Directory.Exists(root))Directory.Delete(root);
  }
 }
}
