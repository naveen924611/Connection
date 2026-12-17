using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Demand-based pacing. The slowest endpoint and time spent waiting for
// the network set the practical rate below the hardware-dependent ceiling.
class Performance {
 [StructLayout(LayoutKind.Sequential)] struct Memory {
  public uint length,load;
  public ulong total,free,page,freePage,virt,freeVirt,extended;
 }
 [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory info);
 [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
 static Memory Read(){var m=new Memory{length=64};GlobalMemoryStatusEx(ref m);return m;}
 public static readonly bool Fast=Environment.ProcessorCount>=8&&Read().total>=11UL*1024*1024*1024;
 readonly int floor=Fast?17:Environment.ProcessorCount>=6?25:33;
 int local,remote;
 public volatile bool Accelerated;
 int lightSamples;
 long idle,kernel,user;
 readonly Stopwatch sample=Stopwatch.StartNew();
 double work;
 public Performance(){local=floor;GetSystemTimes(out idle,out kernel,out user);}
 public int Local {
  get{
   if(sample.ElapsedMilliseconds>=1000){
    sample.Restart();long i,k,u;
    if(GetSystemTimes(out i,out k,out u)){
     long total=k-kernel+u-user;
     double load=total>0?1-(double)(i-idle)/total:0;
     idle=i;kernel=k;user=u;
     var mem=Read();
     // A smaller PC with working acceleration can still reach the
     // 60 Hz target. Increase gradually and back off on system pressure.
     lightSamples=Accelerated&&load<.65&&mem.load<82?Math.Min(3,lightSamples+1):0;
     if(load>.88||mem.load>=90)local=Math.Min(85,local+10);
     else if(load<.75&&mem.load<85){
      int lower=lightSamples>=2?17:floor;
      if(local>lower)local=Math.Max(lower,local-4);
      else if(!Accelerated)local=Math.Max(local,floor);
     }
    }
   }
   return local;
  }
 }
 public void Feedback(int demand){remote=Math.Max(0,Math.Min(100,demand));}
 public int Interval(double elapsed){
  work=work*.82+Math.Min(120,elapsed)*.18;
  return Math.Max(Math.Max(Local,remote),(int)Math.Min(100,work*1.08));
 }
}

// A private high-resolution timer avoids changing the whole system's
// timer period. Use a normal sleep on older Windows builds.
sealed class Pacer:IDisposable {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr attr,string name,uint flags,uint access);
 [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr handle,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);
 [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint timeout);
 [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
 readonly IntPtr timer=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);
 public void Wait(double milliseconds){
  if(milliseconds<=0)return;
  long due=-(long)Math.Max(1,10000*milliseconds);
  if(timer!=IntPtr.Zero&&SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false)){
   WaitForSingleObject(timer,(uint)milliseconds+30);return;
  }
  System.Threading.Thread.Sleep((int)Math.Ceiling(milliseconds));
 }
 public void Dispose(){if(timer!=IntPtr.Zero)CloseHandle(timer);}
}
