using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.IO;

// A top-down 32-bit DIB is both the GDI destination and the bitmap read
// by the motion detector. Reuse two of these for the entire session.
sealed class CaptureBuffer:IDisposable {
 [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
 [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,int[] info,uint usage,out IntPtr bits,IntPtr mapping,uint offset);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr handle);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
 [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest,int x,int y,int width,int height,IntPtr source,int sx,int sy,int operation);
 [DllImport("gdi32.dll")] static extern bool GdiFlush();
 IntPtr dc,dib,prior;
 public Bitmap Image;
 public CaptureBuffer(int width,int height){
  try{
   dc=CreateCompatibleDC(IntPtr.Zero);
   int[] header={40,width,-height,0x200001,0,0,0,0,0,0,0};
   IntPtr ptr;
   dib=CreateDIBSection(dc,header,0,out ptr,IntPtr.Zero,0);
   if(dc==IntPtr.Zero||dib==IntPtr.Zero||ptr==IntPtr.Zero)throw new IOException();
   prior=SelectObject(dc,dib);
   if(prior==IntPtr.Zero)throw new IOException();
   Image=new Bitmap(width,height,width*4,PixelFormat.Format32bppRgb,ptr);
  }catch{Dispose();Image=new Bitmap(width,height,PixelFormat.Format32bppRgb);}
 }
 public void Grab(Rectangle source){
  if(dc!=IntPtr.Zero&&source.Size==Image.Size){
   var desktop=GetDC(IntPtr.Zero);
   try{
    if(desktop!=IntPtr.Zero&&BitBlt(dc,0,0,source.Width,source.Height,desktop,source.X,source.Y,0x00cc0020)&&GdiFlush())return;
   }finally{if(desktop!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,desktop);}
  }
  Frames.Capture(Image,source);
 }
 public void Dispose(){
  if(Image!=null){Image.Dispose();Image=null;}
  if(prior!=IntPtr.Zero)SelectObject(dc,prior);
  if(dib!=IntPtr.Zero)DeleteObject(dib);
  if(dc!=IntPtr.Zero)DeleteDC(dc);
  prior=dib=dc=IntPtr.Zero;
 }
}
