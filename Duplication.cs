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
 [StructLayout(LayoutKind.Sequential)]
 struct Box {public int left,top,front,right,bottom,back;}
 delegate void CopyRegion(IntPtr self,IntPtr dst,uint index,int x,int y,int z,IntPtr src,uint srcIndex,ref Box box);
 delegate int Metadata(IntPtr session,int size,IntPtr rects,out int bytes);
 Metadata getDirty,getMoves;
 CopyRegion region;
 readonly int[] rectangles=new int[4096];
 public Rectangle Damage {get;private set;}
 Bitmap recent,older;
 public Point Delta {get;private set;}
 unsafe bool ReadRects(Metadata get,int stride,Rectangle bounds,ref Rectangle damage){
  int length;int largest=0;
  fixed(int* buffer=rectangles){
   if(get(session,rectangles.Length*4,(IntPtr)buffer,out length)!=0||length<0||
      length>rectangles.Length*4||length%(4*stride)!=0)return false;
   for(int i=0;i<length/4;i+=stride){
    int k=i+stride-4;
    int x=buffer[k],y=buffer[k+1],r=buffer[k+2],b=buffer[k+3];
    if(x<0||y<0||r<=x||b<=y||r>bounds.Width||b>bounds.Height)return false;
    var rect=Rectangle.FromLTRB(x,y,r,b);
    Frames.AddDamage(ref damage,rect);
    if(stride==6&&rect.Width*rect.Height>largest){
     largest=rect.Width*rect.Height;
     if(buffer[i]>=0&&buffer[i+1]>=0&&buffer[i]<bounds.Width&&buffer[i+1]<bounds.Height)
      Delta=new Point(x-buffer[i],y-buffer[i+1]);
    }
   }
  }
  return true;
 }
 // Include move destinations and dirty rectangles. Any incomplete metadata
 // triggers a full copy. Sample the final surface, never infer dirty pixels.
 Rectangle Changed(Rectangle all,Info info,bool full){
  Delta=Point.Empty;Rectangle damage=Rectangle.Empty;
  if(full||info.metadata==0||!ReadRects(getMoves,6,all,ref damage)||
     !ReadRects(getDirty,4,all,ref damage)||damage.IsEmpty||
     damage.Width*damage.Height>=all.Width*all.Height*2/3)return all;
  return damage;
 }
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
  region=Method<CopyRegion>(context,46);
  getDirty=Method<Metadata>(session,9);getMoves=Method<Metadata>(session,10);
  acquire=Method<Acquire>(session,8);releaseFrame=Method<ReleaseFrame>(session,14);
  blit=Method<CopyTexture>(context,47);map=Method<Map>(context,14);unmap=Method<Unmap>(context,15);
  return true;
 }
 // 1 fresh, 0 unchanged, -1 lost or unsupported.
 public int Read(Bitmap dst,Bitmap previous,uint timeout){
  bool first=previous==null;
  for(int i=0;i<12;i++){
   int state=Next(dst,previous,timeout);
   if(state!=1||!first)return state;
   for(int y=20;y<dst.Height;y+=107)for(int x=30;x<dst.Width;x+=131)
    if((dst.GetPixel(x,y).ToArgb()&0xffffff)!=0)return 1;
   System.Threading.Thread.Sleep(35);
  }
  return -1;
 }
 internal static bool Restore(Bitmap dst,Bitmap previous,Rectangle restore,Rectangle damage){
  if(damage.Size==dst.Size||damage.Contains(restore))return true;
  var prev=previous.LockBits(restore,ImageLockMode.ReadOnly,previous.PixelFormat);
  try{
   var next=dst.LockBits(restore,ImageLockMode.WriteOnly,dst.PixelFormat);
   try{
    int bytes=restore.Width*4;
    if(prev.Stride<bytes||next.Stride<bytes)return false;
    if(prev.Stride==bytes&&next.Stride==bytes)
     Copy(next.Scan0,prev.Scan0,(UIntPtr)(uint)(restore.Height*bytes));
    else for(int row=0;row<restore.Height;row++)
     Copy(IntPtr.Add(next.Scan0,row*next.Stride),IntPtr.Add(prev.Scan0,row*prev.Stride),(UIntPtr)(uint)bytes);
    return true;
   }finally{dst.UnlockBits(next);}
  }finally{previous.UnlockBits(prev);}
 }
 int Next(Bitmap dst,Bitmap previous,uint timeout){
  bool first=previous==null;
  // In the two-buffer rotation the old destination is just one update
  // behind previous. Reconcile that region only. A new pair or session
  // always starts from a complete image.
  var restore=previous==recent&&dst==older?Damage:new Rectangle(Point.Empty,dst.Size);
  Info info;IntPtr resource;int result=acquire(session,first?500u:timeout,out info,out resource);
  if(result==unchecked((int)0x887a0027)&&!first)return 0;
  if(result<0)return -1;
  IntPtr texture=IntPtr.Zero;
  try{
   if(!first&&info.present==0)return 0;
   if(Marshal.QueryInterface(resource,ref textureId,out texture)<0)return -1;
   Texture desc;Method<DescribeTexture>(texture,10)(texture,out desc);
   if(desc.width!=dst.Width||desc.height!=dst.Height||desc.format!=87)return -1;
   var all=new Rectangle(Point.Empty,dst.Size);
   Damage=Changed(all,info,first);
   if(Damage==all)blit(context,staging,texture);
   else{
    var box=new Box{left=Damage.X,top=Damage.Y,right=Damage.Right,bottom=Damage.Bottom,back=1};
    region(context,staging,0,0,0,0,texture,0,ref box);
   }
  }finally{Release(ref texture);Release(ref resource);releaseFrame(session);}
  // The destination alternates between two buffers. Restore its baseline
  // while the GPU transfers the new region into staging memory.
  if(!Restore(dst,previous,restore,Damage))return -1;
  Mapped view;
  if(map(context,staging,0,1,0,out view)<0)return -1;
  try{
   int bytes=Damage.Width*4;
   if(view.pitch<bytes||view.data==IntPtr.Zero)return -1;
   var data=dst.LockBits(Damage,ImageLockMode.WriteOnly,dst.PixelFormat);
   try{
    if(data.Stride==bytes&&view.pitch==bytes)Copy(data.Scan0,view.data,(UIntPtr)(uint)(bytes*Damage.Height));
    else for(int y=0;y<Damage.Height;y++)Copy(IntPtr.Add(data.Scan0,y*data.Stride),IntPtr.Add(view.data,y*view.pitch),(UIntPtr)(uint)bytes);
   }finally{dst.UnlockBits(data);}
  }finally{unmap(context,staging,0);}
  older=previous;recent=dst;
  return 1;
 }
 public void Dispose(){Release(ref staging);Release(ref session);Release(ref context);Release(ref device);}
}

// A newly attached display may provide blank frames briefly. Adding or
// removing another monitor may invalidate an existing duplication session.
sealed class ScreenCapture:IDisposable {
 readonly string name;
 readonly Rectangle rect;
 readonly bool enabled;
 static int generation;
 public static void LayoutChanged(){System.Threading.Interlocked.Increment(ref generation);}
 int seen=System.Threading.Volatile.Read(ref generation);
 int attempts;
 readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch();
 public Duplication Device {get;private set;}
 public ScreenCapture(string name,Rectangle rect,bool enabled){
  this.name=name;this.rect=rect;this.enabled=enabled;
  if(enabled)Device=Duplication.Open(name,rect);
  elapsed.Start();
 }
 public bool Retry(){
  int current=System.Threading.Volatile.Read(ref generation);
  if(current!=seen){seen=current;attempts=0;elapsed.Restart();}
  if(!enabled||Device!=null||attempts>=3||elapsed.ElapsedMilliseconds<650*(1<<attempts))return false;
  attempts++;elapsed.Restart();
  Device=Duplication.Open(name,rect);
  return Device!=null;
 }
 public void Lost(){
  if(elapsed.ElapsedMilliseconds>3000)attempts=0;
  Dispose();elapsed.Restart();
 }
 public void Dispose(){if(Device!=null){Device.Dispose();Device=null;}}
}
