using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;

// Every move in an update has one displacement. All source pixels are
// checked against the last sent capture before the receiver can reuse them.
static unsafe class Motion {
 [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)] static extern int memcmp(byte* a,byte* b,UIntPtr n);
 [DllImport("kernel32.dll",EntryPoint="RtlMoveMemory")] static extern void Move(byte* dest,byte* src,UIntPtr count);
 const int Step=32;
 static bool Equal(BitmapData a,BitmapData b,int x,int y,int w,int h,int dx,int dy){
  int sx=x-dx,sy=y-dy;
  if(sx<0||sy<0||sx+w>a.Width||sy+h>a.Height)return false;
  byte* p=(byte*)a.Scan0+a.Stride*sy+sx*4;
  byte* q=(byte*)b.Scan0+b.Stride*y+x*4;
  // Up to 65,000 short rows per pass at 1080p. Keep the common
  // 32-pixel span in managed code instead of crossing into CRT per row.
  int strideA=a.Stride,strideB=b.Stride;
  for(int j=0;j<h;j++,p+=strideA,q+=strideB){
   int k=0;
   for(;k+8<=w;k+=8){
    long* l=(long*)(p+4*k);long* r=(long*)(q+4*k);
    if(((l[0]^r[0])|(l[1]^r[1])|(l[2]^r[2])|(l[3]^r[3]))!=0)return false;
   }
   for(;k<w;k++)if(((int*)p)[k]!=((int*)q)[k])return false;
  }
  return true;
 }
 // Sparse features estimate vertical motion. A wrong prediction only
 // costs time because Equal checks each whole candidate before copying.
 static int Scroll(BitmapData a,BitmapData b){
  int votes=0,best=0,samples=0;
  int* counts=stackalloc int[513];
  for(int i=0;i<513;i++)counts[i]=0;
  for(int y=12;y<a.Height-8;y+=27)for(int x=18+(y%53);x<a.Width-16;x+=113){
   byte* cur=(byte*)b.Scan0+y*b.Stride+x*4;
   byte* old=(byte*)a.Scan0+y*a.Stride+x*4;
   if(*(long*)cur==*(long*)old||*(long*)cur==*(long*)(cur+b.Stride))continue;
   int hits=0,match=0;
   for(int d=Math.Max(-256,y-a.Height+8);d<=Math.Min(y,256);d++){
    byte* p=old-d*a.Stride;
    if(*(long*)cur!=*(long*)p||*(long*)(cur+b.Stride)!=*(long*)(p+a.Stride)||
       *(long*)(cur+5*b.Stride)!=*(long*)(p+5*a.Stride)||memcmp(cur,p,(UIntPtr)48)!=0)continue;
    if(++hits>1)break;
    match=d;
   }
   if(hits==1){
    int n=++counts[match+256];if(n>votes){votes=n;best=match;}
    if(n>=6)return best;
   }
   if(++samples>=90)return votes>=2?best:0;
  }
  return votes>=2?best:0;
 }
 // Cursor and compositor timestamps can differ by a refresh. Find a
 // nearby displacement using a few changed, textured spans. A prediction
 // never authorizes reuse by itself; Equal still checks every source tile.
 static Point Refine(BitmapData a,BitmapData b,Rectangle damage,int dx,int dy){
  const int radius=12,diameter=radius*2+1;
  int* votes=stackalloc int[diameter*diameter];
  for(int i=0;i<diameter*diameter;i++)votes[i]=0;
  int tries=0;
  for(int y=damage.Top+7;y<damage.Bottom-4;y+=23){
   for(int x=damage.Left+3+y%31;x<damage.Right-8;x+=53){
    byte* cur=(byte*)b.Scan0+y*b.Stride+x*4;
    byte* old=(byte*)a.Scan0+y*a.Stride+x*4;
    if(*(long*)cur==*(long*)old||*(long*)cur==*(long*)(cur+8))continue;
    int found=-1;
    for(int v=Math.Max(-radius,y-dy-a.Height+5);v<=Math.Min(radius,y-dy)&&found!=-2;v++){
     int min=Math.Max(-radius,x-dx-a.Width+8),max=Math.Min(radius,x-dx);
     for(int u=min;u<=max;u++){
      byte* p=old-(dy+v)*a.Stride-(dx+u)*4;
      if(*(long*)p!=*(long*)cur||*(long*)(p+8)!=*(long*)(cur+8)||
         *(long*)(p+16)!=*(long*)(cur+16)||*(long*)(p+24)!=*(long*)(cur+24)||
         *(long*)(p+4*a.Stride)!=*(long*)(cur+4*b.Stride))continue;
      if(found>=0){found=-2;break;}
      found=(v+radius)*diameter+u+radius;
     }
    }
    if(found>=0&&++votes[found]>=3)return new Point(dx+found%diameter-radius,dy+found/diameter-radius);
    if(++tries==20)return new Point(dx,dy);
   }
  }
  return new Point(dx,dy);
 }
 static void Merge(List<Rectangle> patches,Rectangle rect){
  for(int i=patches.Count-1;i>=0;i--){
   var p=patches[i];
   if(p.Bottom==rect.Top&&p.X==rect.X&&p.Width==rect.Width){p.Height+=rect.Height;patches[i]=p;return;}
  }
  patches.Add(rect);
 }
 // A scroll usually ends between two tile boundaries. Retain the exact
 // matching rows at either end instead of retransmitting the entire band.
 // Vertical moves only, so neighbouring columns have independent sources.
 static Rectangle TrimScroll(BitmapData a,BitmapData b,Rectangle run,int dy,List<Rectangle> moves){
  int top=run.Top,bottom=run.Bottom;
  while(top<bottom&&Equal(a,b,run.X,top,run.Width,1,0,dy))top++;
  while(top<bottom&&Equal(a,b,run.X,bottom-1,run.Width,1,0,dy))bottom--;
  if(top>run.Top)moves.Add(new Rectangle(run.X,run.Top,run.Width,top-run.Top));
  if(bottom<run.Bottom)moves.Add(new Rectangle(run.X,bottom,run.Width,run.Bottom-bottom));
  return new Rectangle(run.X,top,run.Width,bottom-top);
 }
 public static byte[] Encode(Bitmap last,Bitmap now,Point previous,Point cursor,Rectangle damage=default(Rectangle),Point delta=default(Point)){
  var all=new Rectangle(Point.Empty,now.Size);
  if(last==null)return Frames.Pack(now,new[]{all},cursor);
  if(damage.IsEmpty)damage=all;
  var patches=new List<Rectangle>();var moves=new List<Rectangle>();
  var a=last.LockBits(all,ImageLockMode.ReadOnly,last.PixelFormat);
  var b=now.LockBits(all,ImageLockMode.ReadOnly,now.PixelFormat);
  int dx=0,dy=0,area=0;
  try{
   if(!delta.IsEmpty){dx=delta.X;dy=delta.Y;}
   else{
    bool moved=cursor.X>=0&&previous.X>=0&&cursor!=previous;
    if(moved){dx=cursor.X-previous.X;dy=cursor.Y-previous.Y;}
    else dy=Scroll(a,b);
    if((moved||dy==0)&&damage.Width*damage.Height>=65536){
     var hint=Refine(a,b,damage,dx,dy);dx=hint.X;dy=hint.Y;
    }
   }
   for(int y=damage.Top/Step*Step;y<damage.Bottom;y+=Step){
    int h=Math.Min(Step,all.Height-y),start=0,kind=0;
    for(int x=damage.Left/Step*Step;;x+=Step){
     int w=x>=damage.Right?0:Math.Min(Step,all.Width-x),next=0;
     if(w>0&&!Equal(a,b,x,y,w,h,0,0))
      next=(dx!=0||dy!=0)&&Equal(a,b,x,y,w,h,dx,dy)?1:2;
     if(next!=kind){
      var run=new Rectangle(start,y,Math.Min(x,all.Width)-start,h);
      if(kind==1)moves.Add(run);
      if(kind==2){
       if(dx==0&&dy!=0&&run.Width>=128)run=TrimScroll(a,b,run,dy,moves);
       if(run.Height>0){Merge(patches,run);area+=run.Width*run.Height;}
      }
      kind=next;start=x;
     }
     if(w<=0)break;
    }
   }
  }finally{last.UnlockBits(a);now.UnlockBits(b);}
  if(area>all.Width*all.Height/2||patches.Count>40||moves.Count>512)return Frames.Pack(now,new[]{all},cursor);
  if(moves.Count==0)return Frames.Pack(now,patches.ToArray(),cursor);
  // Move downstream rows first, then downstream spans within each row.
  moves.Sort(delegate(Rectangle l,Rectangle r){
   if(l.Y!=r.Y)return dy>0?r.Y-l.Y:l.Y-r.Y;
   return dx>0?r.X-l.X:l.X-r.X;
  });
  return Frames.Pack(now,patches.ToArray(),cursor,moves,dx,dy);
 }
 public static void Apply(Bitmap canvas,BinaryReader reader,int count,ref Rectangle damage){
  if(count<1||count>512)throw new IOException("Invalid move count");
  int dx=reader.ReadInt32(),dy=reader.ReadInt32(),w=canvas.Width,h=canvas.Height;
  if(dx<=-w||dx>=w||dy<=-h||dy>=h)throw new IOException("Invalid motion");
  var data=canvas.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,canvas.PixelFormat);
  try{
   int budget=w*h;
   for(int i=0;i<count;i++){
    int x=reader.ReadUInt16(),y=reader.ReadUInt16(),rw=reader.ReadUInt16(),rh=reader.ReadUInt16();
    if(rw<1||rh<1||x+rw>w||y+rh>h||x-dx<0||y-dy<0||x-dx+rw>w||y-dy+rh>h||(budget-=rw*rh)<0)throw new IOException("Invalid move bounds");
    Frames.AddDamage(ref damage,new Rectangle(x,y,rw,rh));
    for(int j=0;j<rh;j++){
     int row=y+(dy>0?rh-1-j:j);
     byte* p=(byte*)data.Scan0+row*data.Stride+x*4;
     Move(p,p-dy*data.Stride-dx*4,(UIntPtr)(uint)(rw*4));
    }
   }
  }finally{canvas.UnlockBits(data);}
 }
}
