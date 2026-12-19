using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Linq;
class Workload {
 const int W=1920,H=1080;
 static Bitmap New(){return new Bitmap(W,H,PixelFormat.Format32bppRgb);}
 static void Run(bool scroll,bool optimized,bool jitter=false){
  using(var doc=new Bitmap(1472,2400,PixelFormat.Format32bppRgb))
  using(var a=New())using(var b=New()){
   using(var g=Graphics.FromImage(doc))using(var font=new Font("Consolas",14)){
    g.Clear(Color.White);
    var rand=new Random(419);
    for(int y=0;y<2380;y+=24){
     g.DrawString((y/24).ToString("000")+"     Connection  |  Local display    "+rand.Next()+"    "+new string('W',rand.Next(12,70)),font,Brushes.MidnightBlue,5,y);
    }
   }
   var times=new double[41];var encode=new double[41];var decode=new double[41];long bytes=0;Bitmap canvas=null,prev=null,now=a;
   try{
    for(int i=0;i<times.Length;i++){
     var p=new Point(105+(scroll?0:i*7),80+(scroll?0:i*3));
     using(var g=Graphics.FromImage(now)){
      g.Clear(Color.SlateGray);g.DrawImage(doc,new Rectangle(p.X,p.Y,1472,864),0,scroll?i*33:0,1472,864,GraphicsUnit.Pixel);
     }
     var t=Stopwatch.StartNew();
     // The pointer is sampled independently of the compositor. Simulate
     // a varying offset between the pointer and the displayed window.
     var hint=new Point(p.X-(scroll?0:7),p.Y-3*(scroll?0:1));
     if(jitter)hint.Offset(i%7-3,i%5-2);
     byte[] msg=optimized?Motion.Encode(prev,now,hint,p):Frames.Pack(now,Frames.Diff(prev,now),p);
     encode[i]=t.Elapsed.TotalMilliseconds;
     Frames.Apply(ref canvas,msg);
     times[i]=t.Elapsed.TotalMilliseconds;
     decode[i]=times[i]-encode[i];
     if(i>0)bytes+=msg.Length;
     for(int y=6;y<H;y+=29)for(int x=6;x<W;x+=31){
      int d=Math.Abs(canvas.GetPixel(x,y).G-now.GetPixel(x,y).G);
      if(d>85)throw new Exception("Pixel mismatch "+x+","+y+" frame "+i);
     }
     prev=now;now=now==a?b:a;
    }
   }finally{if(canvas!=null)canvas.Dispose();}
   Array.Sort(times);Array.Sort(encode);Array.Sort(decode);
   Console.WriteLine("{0} {1} median {2:F2} ms, p95 {3:F2} ms, {4:N0} bytes/update (encode {5:F2}, decode {6:F2})",optimized?"Motion":"1.4",scroll?"scroll":jitter?"drag with pointer jitter":"drag",times[20],times[38],bytes/40,encode[20],decode[20]);
  }
 }
 public static void Check(bool quick=false){if(!quick)Run(true,false);Run(true,true);if(!quick)Run(false,false);Run(false,true);Run(false,true,true);}
}



