using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Diagnostics;

static class PaintBench {
 const int Samples=65;
 static void Time(string name,Action paint){
  var times=new double[Samples];
  var t=Stopwatch.StartNew();
  for(int i=-5;i<Samples;i++){
   t.Restart();paint();t.Stop();
   if(i>=0)times[i]=t.Elapsed.TotalMilliseconds;
  }
  Array.Sort(times);
  Console.WriteLine("{0} median {1:F3} p95 {2:F3} ms",name,times[Samples/2],times[61]);
 }
 public static void Run(){
  using(var src=new Bitmap(1920,1080,PixelFormat.Format32bppRgb))
  using(var dst=new Bitmap(1600,900,PixelFormat.Format32bppRgb))
  using(var canvas=Graphics.FromImage(dst))
  using(var win=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-5000,-5000),ClientSize=dst.Size}){
   using(var g=Graphics.FromImage(src)){g.Clear(Color.Navy);g.FillRectangle(Brushes.Orange,800,380,320,320);}
   var all=new Rectangle(Point.Empty,src.Size);
   var small=new Rectangle(800,380,320,320);
   var box=new Rectangle(Point.Empty,dst.Size);
   Time("CPU GDI+ scaled",delegate{canvas.Clear(Color.Black);canvas.DrawImage(src,box,0,0,1920,1080,GraphicsUnit.Pixel);});
   Time("CPU direct scaled",delegate{if(!Blit.Paint(canvas,src,box))throw new Exception();});
   if(dst.GetPixel(800,450).R<245||dst.GetPixel(10,20).B<120)throw new Exception("Wrong CPU pixel");
   win.Show();Application.DoEvents();
   using(var gpu=Presenter.Open(win.Handle)){
    if(gpu==null){Console.WriteLine("No GPU");return;}
    var cursor=new Point(-1,-1);
    Time("GPU full upload and swap",delegate{if(!gpu.Draw(src,box,dst.Size,cursor,true))throw new Exception();});
    Time("GPU partial upload and swap",delegate{if(!gpu.Upload(src,small)||!gpu.Present(src.Size,box,dst.Size,cursor))throw new Exception();});
    Time("GPU cursor and swap",delegate{if(!gpu.Draw(src,box,dst.Size,cursor,false))throw new Exception();});
   }
   win.Close();
  }
 }
}
