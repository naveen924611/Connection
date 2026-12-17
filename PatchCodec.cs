using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Fast lossless patches using Windows' built-in XPRESS codec.
// Each stream thread owns its buffers. Never trust a size from a packet.
static class PatchCodec {
 const int MaxBytes=1024*1024;
 [DllImport("cabinet.dll")] static extern bool CreateCompressor(uint algorithm,IntPtr allocator,out IntPtr handle);
 [DllImport("cabinet.dll")] static extern bool CreateDecompressor(uint algorithm,IntPtr allocator,out IntPtr handle);
 [DllImport("cabinet.dll")] static extern bool CloseCompressor(IntPtr handle);
 [DllImport("cabinet.dll")] static extern bool CloseDecompressor(IntPtr handle);
 [DllImport("cabinet.dll")] static extern bool Compress(IntPtr handle,byte[] input,UIntPtr size,byte[] output,UIntPtr capacity,out UIntPtr written);
 [DllImport("cabinet.dll")] static extern bool Decompress(IntPtr handle,IntPtr input,UIntPtr size,byte[] output,UIntPtr capacity,out UIntPtr written);
 [ThreadStatic] static byte[] raw;
 [ThreadStatic] static byte[] compressed;
 static UIntPtr Size(int n){return (UIntPtr)(uint)n;}
 static void Transfer(Bitmap image,Rectangle area,bool read){
  var data=image.LockBits(area,read?ImageLockMode.ReadOnly:ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
  try{
   int row=area.Width*4;
   if(read){
    for(int i=0;i<area.Height;i++)Marshal.Copy(IntPtr.Add(data.Scan0,i*data.Stride),raw,i*row,row);
   }else{
    for(int i=0;i<area.Height;i++)Marshal.Copy(raw,i*row,IntPtr.Add(data.Scan0,i*data.Stride),row);
   }
  }finally{image.UnlockBits(data);}
 }
 public static bool Write(BinaryWriter writer,Bitmap image,Rectangle area){
  int length=area.Width*area.Height*4;
  if(length>MaxBytes||image.PixelFormat!=PixelFormat.Format32bppRgb)return false;
  if(raw==null)raw=new byte[MaxBytes];
  if(compressed==null)compressed=new byte[MaxBytes];
  IntPtr handle;
  if(!CreateCompressor(3,IntPtr.Zero,out handle))return false;
  try{
   Transfer(image,area,true);
   UIntPtr count;
   int limit=Math.Min(MaxBytes,Math.Max(512,length/5));
   if(!Compress(handle,raw,Size(length),compressed,Size(limit),out count))return false;
   int n=(int)count.ToUInt32();
   writer.Write(-n);writer.Write((ushort)area.Width);writer.Write((ushort)area.Height);
   writer.Write(compressed,0,n);
   return true;
  }finally{CloseCompressor(handle);}
 }
 public static unsafe Rectangle Read(BinaryReader reader,byte[] packet,Bitmap image,int x,int y,int length){
  int w=reader.ReadUInt16(),h=reader.ReadUInt16();
  int pos=(int)reader.BaseStream.Position;
  if(w<1||h<1||x<0||y<0||x>image.Width-w||y>image.Height-h||w*h>MaxBytes/4||
     length<1||length>MaxBytes||length>packet.Length-pos)throw new IOException("Invalid lossless patch");
  if(raw==null)raw=new byte[MaxBytes];
  IntPtr handle;
  if(!CreateDecompressor(3,IntPtr.Zero,out handle))throw new IOException("Windows XPRESS unavailable");
  try{
   UIntPtr count;
   fixed(byte* ptr=packet){
    if(!Decompress(handle,(IntPtr)(ptr+pos),Size(length),raw,Size(w*h*4),out count)||count!=Size(w*h*4))
     throw new IOException("Incomplete lossless patch");
   }
   var area=new Rectangle(x,y,w,h);
   Transfer(image,area,false);
   reader.BaseStream.Position=pos+length;
   return area;
  }finally{CloseDecompressor(handle);}
 }
}
