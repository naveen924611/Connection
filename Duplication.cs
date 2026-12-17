using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Windows Desktop Duplication. Only activate an exact match for the new
// virtual output. Never take the first available output as a substitute.
sealed class Duplication:IDisposable {
 [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid,out IntPtr factory);
 [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter,int type,IntPtr module,uint flags,IntPtr levels,uint n,uint version,out IntPtr device,out uint feature,out IntPtr immediate);
 [DllImport("kernel32.dll",EntryPoint="RtlMoveMemory")] static extern void Copy(IntPtr dst,IntPtr src,UIntPtr size);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Output {
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
  public int left,top,right,bottom,attached,rotation;
  public IntPtr monitor;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct Texture {public uint width,height,mips,layers,format,samples,quality,usage,bind,access,misc;}
 [StructLayout(LayoutKind.Sequential)]
 struct Mapped {public IntPtr data;public int pitch,depth;}
 [StructLayout(LayoutKind.Sequential)]
 struct Info {public long present,mouse;public uint frames,merged,protectedContent;public int x,y,visible;public uint metadata,shape;}
 delegate int Enumerate(IntPtr self,uint index,out IntPtr value);
 delegate int Describe(IntPtr self,out Output desc);
 delegate int Duplicate(IntPtr self,IntPtr device,out IntPtr session);
 delegate int CreateTexture(IntPtr self,ref Texture desc,IntPtr initial,out IntPtr value);
 delegate int Acquire(IntPtr self,uint timeout,out Info info,out IntPtr resource);
 delegate int ReleaseFrame(IntPtr self);
 delegate void DescribeTexture(IntPtr self,out Texture desc);
 delegate void CopyTexture(IntPtr self,IntPtr dst,IntPtr src);
 delegate int Map(IntPtr self,IntPtr resource,uint index,uint mode,uint flags,out Mapped view);
 delegate void Unmap(IntPtr self,IntPtr resource,uint index);
 static T Method<T>(IntPtr obj,int slot) where T:class {
  if(obj==IntPtr.Zero)throw new InvalidOperationException();
  return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size),typeof(T));
 }
 static void Release(ref IntPtr p){if(p!=IntPtr.Zero){Marshal.Release(p);p=IntPtr.Zero;}}
 IntPtr device,context,session,staging;
 Acquire acquire;ReleaseFrame releaseFrame;CopyTexture blit;Map map;Unmap unmap;
 static Guid textureId=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
 public static Duplication Open(string name,Rectangle bounds){
  var d=new Duplication();IntPtr factory=IntPtr.Zero;
  try{
   Guid iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
   if(CreateDXGIFactory1(ref iid,out factory)<0)return null;
   var adapters=Method<Enumerate>(factory,12); // IDXGIFactory1.EnumAdapters1
   IntPtr adapter;
   for(uint i=0;adapters(factory,i,out adapter)==0;i++){
    try{
     var outputs=Method<Enumerate>(adapter,7);IntPtr output;
     for(uint j=0;outputs(adapter,j,out output)==0;j++){
      try{
       Output desc;
       if(Method<Describe>(output,7)(output,out desc)!=0||desc.attached==0||desc.name!=name||
          Rectangle.FromLTRB(desc.left,desc.top,desc.right,desc.bottom)!=bounds||desc.rotation>1)continue;
       if(d.Init(adapter,output,bounds))return d;
       d.Dispose();return null;
      }finally{Release(ref output);}
     }
    }finally{Release(ref adapter);}
   }
  }catch{d.Dispose();}finally{Release(ref factory);}
  return null;
 }
 bool Init(IntPtr adapter,IntPtr output,Rectangle bounds){
  Guid id=new Guid("00cddea8-939b-4b83-a340-a685226666cc");
  IntPtr ext;uint level;
  if(Marshal.QueryInterface(output,ref id,out ext)<0)return false;
  try{
   if(D3D11CreateDevice(adapter,0,IntPtr.Zero,0,IntPtr.Zero,0,7,out device,out level,out context)<0)return false;
   if(Method<Duplicate>(ext,22)(ext,device,out session)<0)return false; // IDXGIOutput1.DuplicateOutput
  }finally{Release(ref ext);}
  var desc=new Texture{width=(uint)bounds.Width,height=(uint)bounds.Height,mips=1,layers=1,format=87,samples=1,usage=3,access=0x20000};
  if(Method<CreateTexture>(device,5)(device,ref desc,IntPtr.Zero,out staging)<0)return false;
  acquire=Method<Acquire>(session,8);releaseFrame=Method<ReleaseFrame>(session,14);
  blit=Method<CopyTexture>(context,47);map=Method<Map>(context,14);unmap=Method<Unmap>(context,15);
  return true;
 }
 // 1 fresh, 0 unchanged, -1 lost or unsupported.
 public int Read(Bitmap dst,bool first){
  for(int i=0;i<4;i++){
   int state=Next(dst,first);
   if(state!=1||!first)return state;
   for(int y=20;y<dst.Height;y+=107)for(int x=30;x<dst.Width;x+=131)
    if((dst.GetPixel(x,y).ToArgb()&0xffffff)!=0)return 1;
   Console.WriteLine("Waiting for initialized desktop surface");
  }
  return -1;
 }
 int Next(Bitmap dst,bool first){
  Info info;IntPtr resource;int result=acquire(session,first?500u:1u,out info,out resource);
  if(result==unchecked((int)0x887a0027)&&!first)return 0;
  if(result<0)return -1;
  IntPtr texture=IntPtr.Zero;
  try{
   if(!first&&info.present==0)return 0;
   if(Marshal.QueryInterface(resource,ref textureId,out texture)<0)return -1;
   Texture desc;Method<DescribeTexture>(texture,10)(texture,out desc);
   if(desc.width!=dst.Width||desc.height!=dst.Height||desc.format!=87)return -1;
   blit(context,staging,texture);
  }finally{Release(ref texture);Release(ref resource);releaseFrame(session);}
  Mapped view;
  if(map(context,staging,0,1,0,out view)<0)return -1;
  try{
   int bytes=dst.Width*4;
   if(view.pitch<bytes||view.data==IntPtr.Zero)return -1;
   var data=dst.LockBits(new Rectangle(Point.Empty,dst.Size),ImageLockMode.WriteOnly,dst.PixelFormat);
   try{
    if(data.Stride==bytes&&view.pitch==bytes)Copy(data.Scan0,view.data,(UIntPtr)(uint)(bytes*dst.Height));
    else for(int y=0;y<dst.Height;y++)Copy(IntPtr.Add(data.Scan0,y*data.Stride),IntPtr.Add(view.data,y*view.pitch),(UIntPtr)(uint)bytes);
   }finally{dst.UnlockBits(data);}
  }finally{unmap(context,staging,0);}
  return 1;
 }
 public void Dispose(){Release(ref staging);Release(ref session);Release(ref context);Release(ref device);}
}

