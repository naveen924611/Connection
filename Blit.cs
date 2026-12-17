using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

static class Blit {
 [DllImport("gdi32.dll")] static extern int StretchDIBits(IntPtr dc,int x,int y,int w,int h,
  int sx,int sy,int sw,int sh,IntPtr src,int[] info,int usage,int op);
 [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
 // Direct top-down BGRA blit. Preserve GDI+ rendering for unusual layouts.
 public static bool Paint(Graphics screen,Bitmap src,Rectangle dst){
  if(src.PixelFormat!=PixelFormat.Format32bppRgb)return false;
  var data=src.LockBits(new Rectangle(Point.Empty,src.Size),ImageLockMode.ReadOnly,src.PixelFormat);
  try{
   if(data.Stride!=src.Width*4)return false;
   int[] header={40,src.Width,-src.Height,0x200001,0,0,0,0,0,0,0};
   IntPtr dc=screen.GetHdc();
   int old=SetStretchBltMode(dc,3);
   try{
    int lines=StretchDIBits(dc,dst.X,dst.Y,dst.Width,dst.Height,0,0,src.Width,src.Height,data.Scan0,header,0,0xcc0020);
    return lines!=0&&lines!=-1;
   }finally{SetStretchBltMode(dc,old);screen.ReleaseHdc(dc);}
  }finally{src.UnlockBits(data);}
 }
}
