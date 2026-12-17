using System;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Windows.Forms;

sealed class Meter {
 readonly Socket socket;
 readonly bool receiver;
 readonly Stopwatch watch=Stopwatch.StartNew();
 long bytes,previous;
 int frames,count;
 readonly double[] gaps=new double[256];
 double first,second;
 int work;
 double lastCpu;
 public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Connection","Metrics");
 string file;
 public volatile string Text="Measuring...";
 public double Fps,Cpu,Ram,Rtt=-1,P95,Rate,StageA,StageB;
 public int RemoteFps=-1,RemoteCpu,RemoteRam;
 public double RemoteP95;
 public bool Logging {get{return file!=null;}}
 public Meter(TcpClient client,bool viewer){
  socket=client==null?null:client.Client;receiver=viewer;
  using(var p=Process.GetCurrentProcess())lastCpu=p.TotalProcessorTime.TotalMilliseconds;
 }
 // Windows SIO_TCP_INFO, version 0. RttUs is the smoothed round trip,
 // independent of frame pacing, remote clock and time spent in the decoder.
 public static double RoundTrip(Socket s){
  if(s==null)return -1;
  try{
   var output=new byte[256];
   int used=s.IOControl(unchecked((int)0xd8000027),new byte[4],output);
   if(used>=24){uint us=BitConverter.ToUInt32(output,20);if(us!=uint.MaxValue&&us!=0)return us/1000.0;}
  }catch(SocketException){}catch(ObjectDisposedException){}catch(NotSupportedException){}
  return -1;
 }
 public void ToggleLog(string folder=null){
  lock(this){
   if(file!=null){file=null;return;}
   folder=folder??Folder;
   Directory.CreateDirectory(folder);
   var path=Path.Combine(folder,(receiver?"viewer-":"host-")+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,5)+".csv");
   File.WriteAllText(path,"utc,mode,fps,frame_gap_p95_ms,tcp_rtt_ms,app_cpu_pct,app_ram_mib,payload_mbps,"+
     (receiver?"decode_ms,paint_ms":"capture_ms,encode_ms")+",viewer_fps,viewer_cpu_pct,viewer_ram_mib,viewer_gap_p95_ms"+Environment.NewLine);
   file=path;
  }
 }
 public void Frame(){
  long now=Stopwatch.GetTimestamp();
  lock(this){
   if(previous>0&&count<gaps.Length)gaps[count++]=(now-previous)*1000.0/Stopwatch.Frequency;
   previous=now;frames++;
  }
 }
 public void Data(int length,double ms,double other=0){
  lock(this){bytes+=length;first+=ms;second+=other;work++;}
 }
 public void Painted(double ms){
  lock(this){second+=ms;Frame();}
 }
 public byte[] Reply(byte ack,byte pace){
  lock(this){
   return new byte[]{ack,pace,(byte)Math.Min(255,Math.Round(Fps)),(byte)Math.Min(100,Math.Round(Cpu)),
    (byte)(int)Ram,(byte)((int)Ram>>8),(byte)Math.Min(255,Math.Round(P95))};
  }
 }
 public void Feedback(byte[] info){
  if(info.Length!=7)return;
  lock(this){RemoteFps=info[2];RemoteCpu=info[3];RemoteRam=info[4]+256*info[5];RemoteP95=info[6];}
 }
 public bool Tick(string mode){
  lock(this){
   if(watch.ElapsedMilliseconds<950)return false;
   double seconds=watch.Elapsed.TotalSeconds;watch.Restart();
   using(var p=Process.GetCurrentProcess()){
    double current=p.TotalProcessorTime.TotalMilliseconds;
    Cpu=Math.Max(0,Math.Min(100,(current-lastCpu)/(10*seconds*Environment.ProcessorCount)));
    lastCpu=current;Ram=p.WorkingSet64/1048576.0;
   }
   Rtt=RoundTrip(socket);Fps=frames/seconds;Rate=bytes*8e-6/seconds;
   StageA=first/Math.Max(1,work);StageB=second/Math.Max(1,receiver?frames:work);
   Array.Sort(gaps,0,count);P95=count==0?0:gaps[(int)Math.Ceiling(count*.95)-1];
   if(frames==0)previous=0;
   string rtt=Rtt<0?"n/a":Rtt.ToString("0.00")+" ms";
   Text=String.Format("{0}  |  {1:F1} FPS  |  RTT {2}  |  {3:F1} Mbps\nCPU {4:F1}%   RAM {5:F0} MiB   p95 gap {6:F1} ms\n{7} {8:F1} ms    {9} {10:F1} ms{11}",
     mode,Fps,rtt,Rate,Cpu,Ram,P95,receiver?"Decode":"Capture",StageA,receiver?"Paint":"Encode",StageB,Logging?"    REC":"");
   if(!receiver&&RemoteFps>=0)Text+=String.Format("\nViewer   {0} FPS   CPU {1}%   RAM {2} MiB",RemoteFps,RemoteCpu,RemoteRam);
   if(file!=null){
    try{File.AppendAllText(file,String.Format(CultureInfo.InvariantCulture,
      "{0:O},{1},{2:F2},{3:F2},{4:F3},{5:F2},{6:F1},{7:F3},{8:F2},{9:F2},{10},{11},{12},{13:F1}\r\n",
      DateTime.UtcNow,mode,Fps,P95,Rtt,Cpu,Ram,Rate,StageA,StageB,RemoteFps,RemoteCpu,RemoteRam,RemoteP95));}
    catch(IOException){file=null;Text+="   Log failed";}catch(UnauthorizedAccessException){file=null;Text+="   Log failed";}
   }
   count=frames=work=0;bytes=0;first=second=0;
   return true;
  }
 }
}

// A non-activating owned window works on both GDI and OpenGL, including
// borderless fullscreen. Sampling does not force a repaint of the frame.
sealed class Overlay:Form {
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
 readonly Label info;
 public Overlay(){
  AutoScaleMode=AutoScaleMode.Dpi;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
  StartPosition=FormStartPosition.Manual;BackColor=Color.FromArgb(15,32,45);Opacity=.92;
  info=new Label{Dock=DockStyle.Fill,Padding=new Padding(10,7,6,4),ForeColor=Color.Honeydew,
   Font=new Font("Consolas",10),Text="Measuring..."};
  Controls.Add(info);
 }
 public void UpdateFor(Form owner,string text){
  var area=owner.RectangleToScreen(owner.ClientRectangle);
  var size=TextRenderer.MeasureText(text,info.Font);
  Bounds=new Rectangle(area.Left+10,area.Top+10,Math.Min(Math.Max(100,area.Width-20),size.Width+30),size.Height+20);
  info.Text=text;
 }
}
