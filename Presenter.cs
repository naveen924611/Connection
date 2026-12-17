using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Windows OpenGL ICD only. Refuse GDI Generic and keep the CPU paint path
// when hardware, texture upload, or presentation is unavailable.
sealed class Presenter:IDisposable {
 const string GL="opengl32.dll";
 const int Texture=0x0DE1;
 [StructLayout(LayoutKind.Sequential)]
 struct Format {
  public ushort size,version;
  public uint flags;
  public byte type,bits,red,rs,green,gs,blue,bs,alpha,asft,acc,ar,ag,ab,aa,depth,stencil,aux,layer,reserved;
  public uint layerMask,visible,damage;
 }
 [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
 [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
 [DllImport("gdi32.dll")] static extern int GetPixelFormat(IntPtr dc);
 [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr dc,ref Format desc);
 [DllImport("gdi32.dll")] static extern int DescribePixelFormat(IntPtr dc,int num,int bytes,out Format desc);
 [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr dc,int num,ref Format desc);
 [DllImport("gdi32.dll")] static extern bool SwapBuffers(IntPtr dc);
 [DllImport(GL)] static extern IntPtr wglCreateContext(IntPtr dc);
 [DllImport(GL)] static extern bool wglDeleteContext(IntPtr ctx);
 [DllImport(GL)] static extern bool wglMakeCurrent(IntPtr dc,IntPtr ctx);
 [DllImport(GL)] static extern IntPtr glGetString(int name);
 [DllImport(GL)] static extern int glGetError();
 [DllImport(GL)] static extern void glClear(int bits);
 [DllImport(GL)] static extern void glViewport(int x,int y,int w,int h);
 [DllImport(GL)] static extern void glEnable(int cap);
 [DllImport(GL)] static extern void glDisable(int cap);
 [DllImport(GL)] static extern void glTexParameteri(int t,int name,int value);
 [DllImport(GL)] static extern void glTexImage2D(int t,int level,int internalFormat,int w,int h,int border,int format,int type,IntPtr pixels);
 [DllImport(GL)] static extern void glTexSubImage2D(int t,int level,int x,int y,int w,int h,int format,int type,IntPtr pixels);
 [DllImport(GL)] static extern void glPixelStorei(int name,int value);
 [DllImport(GL)] static extern void glBegin(int mode);
 [DllImport(GL)] static extern void glEnd();
 [DllImport(GL)] static extern void glColor3f(float r,float g,float b);
 [DllImport(GL)] static extern void glTexCoord2f(float x,float y);
 [DllImport(GL)] static extern void glVertex2f(float x,float y);
 [DllImport(GL)] static extern void glReadPixels(int x,int y,int w,int h,int format,int type,[Out]byte[] bytes);
 IntPtr window,dc,context;bool initialized;
 public string Name;
 public static Presenter Open(IntPtr window){
  var p=new Presenter();p.window=window;
  try{
   p.dc=GetDC(window);if(p.dc==IntPtr.Zero)throw new Exception();
   var fmt=new Format{size=40,version=1,flags=0x25,bits=32};
   int old=GetPixelFormat(p.dc);
   int chosen=old!=0?old:ChoosePixelFormat(p.dc,ref fmt);
   if(chosen==0||DescribePixelFormat(p.dc,chosen,40,out fmt)==0||(fmt.flags&0x65)!=0x25)throw new Exception();
   if(old==0&&!SetPixelFormat(p.dc,chosen,ref fmt))throw new Exception();
   p.context=wglCreateContext(p.dc);
   if(p.context==IntPtr.Zero||!wglMakeCurrent(p.dc,p.context))throw new Exception();
   try{
    p.Name=Marshal.PtrToStringAnsi(glGetString(0x1F01));
    if(string.IsNullOrEmpty(p.Name)||p.Name.Contains("GDI Generic"))throw new Exception();
    glTexParameteri(Texture,0x2801,0x2601);glTexParameteri(Texture,0x2800,0x2601);
    glTexParameteri(Texture,0x2802,0x812F);glTexParameteri(Texture,0x2803,0x812F);
    if(glGetError()!=0)throw new Exception();
   }finally{wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);}
   return p;
  }catch{p.Dispose();return null;}
 }
 static void Arrow(float x,float y,float w,float h,float shade){
  glColor3f(shade,shade,shade);glBegin(4);
  glVertex2f(x,y);glVertex2f(x,y-h);glVertex2f(x+w,y-h*.7f);glEnd();
 }
 // Only the texture upload reads the decoder bitmap. The draw and buffer
 // swap below can run while the next update is being decompressed.
 public bool Upload(Bitmap image,Rectangle damage){
  if(initialized&&damage.IsEmpty)return true;
  if(!wglMakeCurrent(dc,context))return false;
  try{
   var all=new Rectangle(Point.Empty,image.Size);
   var data=image.LockBits(all,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
   try{
    if(data.Stride!=image.Width*4)return false;
    if(!initialized)glTexImage2D(Texture,0,0x8051,image.Width,image.Height,0,0x80E1,0x1401,data.Scan0);
    else{
     damage.Intersect(all);
     if(damage.IsEmpty)return true;
     glPixelStorei(0x0CF2,image.Width); // GL_UNPACK_ROW_LENGTH
     glTexSubImage2D(Texture,0,damage.X,damage.Y,damage.Width,damage.Height,0x80E1,0x1401,
        IntPtr.Add(data.Scan0,damage.Y*data.Stride+damage.X*4));
     glPixelStorei(0x0CF2,0);
    }
    initialized=true;
    return glGetError()==0;
   }finally{image.UnlockBits(data);}
  }finally{wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);}
 }
 public bool Draw(Bitmap image,Rectangle box,Size windowSize,Point pointer,bool upload,byte[] sample=null){
  return Upload(image,upload?new Rectangle(Point.Empty,image.Size):Rectangle.Empty)&&Present(image.Size,box,windowSize,pointer,sample);
 }
 public bool Present(Size image,Rectangle box,Size windowSize,Point pointer,byte[] sample=null){
  if(!wglMakeCurrent(dc,context))return false;
  try{
   glClear(0x4000);glViewport(box.Left,windowSize.Height-box.Bottom,box.Width,box.Height);
   glEnable(Texture);glColor3f(1,1,1);glBegin(7);
   glTexCoord2f(0,0);glVertex2f(-1,1);glTexCoord2f(1,0);glVertex2f(1,1);
   glTexCoord2f(1,1);glVertex2f(1,-1);glTexCoord2f(0,1);glVertex2f(-1,-1);glEnd();glDisable(Texture);
   if(pointer.X>=0){
    float x=2f*pointer.X/image.Width-1,y=1-2f*pointer.Y/image.Height;
    float u=2f/box.Width,v=2f/box.Height;
    Arrow(x,y,17*u,24*v,0);Arrow(x+u,y-3*v,13*u,19*v,1);
   }
   if(sample!=null)glReadPixels(box.Left+box.Width/2,windowSize.Height-box.Bottom+box.Height/2,1,1,0x1908,0x1401,sample);
   return glGetError()==0&&SwapBuffers(dc);
  }finally{wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);}
 }
 public void Dispose(){
  if(context!=IntPtr.Zero){wglDeleteContext(context);context=IntPtr.Zero;}
  if(dc!=IntPtr.Zero){ReleaseDC(window,dc);dc=IntPtr.Zero;}
 }
}
