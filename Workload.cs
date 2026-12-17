using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Linq;
class Workload {
 const int W=1920,H=1080;
 static Bitmap New(){return new Bitmap(W,H,PixelFormat.Format32bppRgb);}
 static void Run(bool scroll,bool optimized){
  using(var doc=new Bitmap(1472,2400,PixelFormat.Format32bppRgb))
  using(var a=New())using(var b=New()){
   using(var g=Graphics.FromImage(doc))using(var font=new Font("Consolas",14)){
    g.Clear(Color.White);
    var rand=new Random(419);
    for(int y=0;y<2380;y+=24){
     g.DrawString((y/24).ToString("000")+"     Connection  |  Local display    "+rand.Next()+"    "+new string('W',rand.Next(12,70)),font,Brushes.MidnightBlue,5,y);
    }
   }
   var times=new double[41];long bytes=0;Bitmap canvas=null,prev=null,now=a;
   try{
    for(int i=0;i<times.Length;i++){
     var p=new Point(105+(scroll?0:i*7),80+(scroll?0:i*3));
     using(var g=Graphics.FromImage(now)){
      g.Clear(Color.SlateGray);g.DrawImage(doc,new Rectangle(p.X,p.Y,1472,864),0,scroll?i*33:0,1472,864,GraphicsUnit.Pixel);
     }
     var t=Stopwatch.StartNew();
     byte[] msg=optimized?Motion.Encode(prev,now,new Point(p.X-(scroll?0:7),p.Y-3*(scroll?0:1)),p):Frames.Pack(now,Frames.Diff(prev,now),p);
     Frames.Apply(ref canvas,msg);
     times[i]=t.Elapsed.TotalMilliseconds;
     if(i>0){bytes+=msg.Length;if(optimized&&msg.Length>150000)Console.WriteLine("Large update at "+i+" size "+msg.Length);}
     for(int y=6;y<H;y+=29)for(int x=6;x<W;x+=31){
      int d=Math.Abs(canvas.GetPixel(x,y).G-now.GetPixel(x,y).G);
      if(d>85)throw new Exception("Pixel mismatch "+x+","+y+" frame "+i);
     }
     prev=now;now=now==a?b:a;
    }
   }finally{if(canvas!=null)canvas.Dispose();}
   Array.Sort(times);
   Console.WriteLine("{0} {1} median {2:F2} ms, p95 {3:F2} ms, {4:N0} bytes/update",optimized?"New":"1.4",scroll?"scroll":"drag",times[20],times[38],bytes/40);
  }
 }
 public static void Check(){Run(true,false);Run(true,true);Run(false,false);Run(false,true);}
}



