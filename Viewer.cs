using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
class Viewer:Form {
 readonly Access mode;
 readonly InputSender sender;
 readonly string peer;
 public bool Interrupted {get;private set;}
 public bool Full {get{return fullscreen;}}
 public bool Accelerated {get{return allowGpu;}}
 readonly object sync=new object();
 readonly System.Windows.Forms.Timer monitor=new System.Windows.Forms.Timer{Interval=1000};
 internal readonly Meter meter;
 Overlay hud;
 bool visibleStats=true;
 long decoded,painted;
 void PositionStats(){
  if(hud!=null&&!hud.IsDisposed&&WindowState!=FormWindowState.Minimized)
   hud.UpdateFor(this,meter.Text+"\nF7 Hide    F9 "+(meter.Logging?"Stop recording":"Record CSV"));
 }
 void ShowStats(){
  if(!visibleStats){if(hud!=null)hud.Hide();return;}
  if(hud==null||hud.IsDisposed)hud=new Overlay();
  PositionStats();if(!hud.Visible)hud.Show(this);
 }
 readonly Performance pace=new Performance();
 Bitmap canvas;
 Point pointer;
 readonly Link link;
 readonly TcpClient client;
 bool fullscreen, inset, pointerHidden;
 volatile bool minimized,ending;
 int redraw,queued;
 bool allowGpu;
 Rectangle damage;
 Presenter gpu;
 readonly string help="   |   F7 Stats    F9 Log    F6 Renderer    F11 Full screen    F8 TV margins    F5 Refresh    Esc Disconnect    Ctrl+Q Quit";
 void Renderer(bool enabled){
  allowGpu=enabled;
  if(gpu!=null){gpu.Dispose();gpu=null;}
  if(enabled&&IsHandleCreated)gpu=Presenter.Open(Handle);
  pace.Accelerated=gpu!=null;
  DoubleBuffered=gpu==null;
  Text="Connection 2.0   |   "+Device.Label(mode)+"   "+peer+"  /  "+(gpu==null?"CPU":"GPU")+help;
  Invalidate();
 }
 protected override void OnHandleDestroyed(EventArgs e){
  if(gpu!=null){gpu.Dispose();gpu=null;}
  base.OnHandleDestroyed(e);
 }
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);
  if(Visible&&allowGpu)Renderer(true);
 }
 protected override void OnPaintBackground(PaintEventArgs e){if(gpu==null)base.OnPaintBackground(e);}
 Rectangle restored;
 FormWindowState prior;
 public bool Quit {get;private set;}
 public string Result="Viewer disconnected.";
 public Viewer(Link l,TcpClient c,bool accelerate=false,Access mode=Access.Extend,string peer="",bool full=false){
  this.mode=mode;this.peer=peer;
  if(mode==Access.Control){visibleStats=false;sender=new InputSender(l,()=>c.Close());}
  meter=new Meter(c,true);
  allowGpu=accelerate;
  link=l;client=c;
  Text="Connection   |   F11 Full screen    F8 TV margins    F5 Refresh    Esc Disconnect    Ctrl+Q Quit";
  BackColor=Color.Black;DoubleBuffered=true;ResizeRedraw=true;
  StartPosition=FormStartPosition.CenterScreen;
  ClientSize=new Size(960,540);MinimumSize=new Size(420,260);
  FormBorderStyle=FormBorderStyle.Sizable;WindowState=FormWindowState.Maximized;
  Shown+=delegate{Renderer(allowGpu);if(full)ToggleFull();if(link!=null){ShowStats();monitor.Start();new Thread(Loop){IsBackground=true}.Start();}};
  monitor.Tick+=delegate{if(meter.Tick(gpu==null?"CPU":"GPU"))PositionStats();};
  LocationChanged+=delegate{PositionStats();};
  Resize+=delegate{
   PositionStats();
   bool was=minimized;minimized=WindowState==FormWindowState.Minimized;
   if(was&&!minimized)Interlocked.Exchange(ref redraw,1);
  };
  Deactivate+=delegate{ReleaseInput();HidePointer(false);};
  Activated+=delegate{HidePointer(fullscreen);};
  FormClosing+=delegate{ending=true;if(sender!=null)sender.Dispose();HidePointer(false);if(client!=null)client.Close();};
  FormClosed+=delegate{monitor.Dispose();if(hud!=null)hud.Dispose();lock(sync){if(canvas!=null){canvas.Dispose();canvas=null;}}};
 }
 void HidePointer(bool hide){
  if(sender!=null||pointerHidden==hide)return;
  if(hide)Cursor.Hide();else Cursor.Show();
  pointerHidden=hide;
 }
 void ToggleFull(){
  if(!fullscreen){
   prior=WindowState;restored=prior==FormWindowState.Normal?Bounds:RestoreBounds;
   var target=Screen.FromControl(this).Bounds;
   WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;Bounds=target;
  }else{
   FormBorderStyle=FormBorderStyle.Sizable;Bounds=restored;WindowState=prior;
  }
  fullscreen=!fullscreen;HidePointer(fullscreen);Invalidate();
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  return HandleShortcut(key)||base.ProcessCmdKey(ref msg,key);
 }
 internal bool HandleShortcut(Keys key){
  switch(key){
   case Keys.Escape:if(fullscreen)ToggleFull();else Close();return true;
   case Keys.Control|Keys.Q:Quit=true;Close();return true;
   case Keys.F11:ToggleFull();return true;
   case Keys.F7:visibleStats=!visibleStats;ShowStats();return true;
   case Keys.F9:
    try{meter.ToggleLog();PositionStats();}catch(Exception e){MessageBox.Show(this,e.Message);}
    return true;
   case Keys.F6:Renderer(gpu==null);return true;
   case Keys.F8:inset=!inset;Invalidate();return true;
   case Keys.F5:Interlocked.Exchange(ref redraw,1);Invalidate();return true;
   default:return false;
  }
 }
 protected override void OnMouseDoubleClick(MouseEventArgs e){
  if(sender==null&&e.Button==MouseButtons.Left)ToggleFull();
  base.OnMouseDoubleClick(e);
 }
 void ReleaseInput(){if(sender!=null)sender.Add(Commands.Make(Commands.Release));}
 bool ReadyForInput(){return sender!=null&&!ending&&Focused&&!minimized&&canvas!=null;}
 void MousePacket(MouseEventArgs e,byte kind){
  if(!ReadyForInput())return;
  Size size;lock(sync){if(canvas==null)return;size=canvas.Size;}
  var p=Commands.Mouse(kind,e.Location,Fit(ClientSize,size,inset),e.Delta);
  if(p!=null)sender.Add(p);else if(kind!=Commands.Move)ReleaseInput();
 }
 protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);MousePacket(e,Commands.Move);}
 protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);MousePacket(e,Commands.Wheel);}
 static byte ButtonCode(MouseButtons b){return b==MouseButtons.Left?Commands.Left:b==MouseButtons.Right?Commands.Right:b==MouseButtons.Middle?Commands.Middle:(byte)0;}
 protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(ButtonCode(e.Button)>0)MousePacket(e,ButtonCode(e.Button));}
 protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(ButtonCode(e.Button)>0)MousePacket(e,(byte)(ButtonCode(e.Button)+1));}
 protected override bool IsInputKey(Keys keyData){
  if(sender!=null&&(keyData&Keys.KeyCode)==Keys.Tab)return true;
  return base.IsInputKey(keyData);
 }
 protected override void OnKeyDown(KeyEventArgs e){
  if(ReadyForInput()){
   if(e.KeyData==(Keys.Control|Keys.Shift|Keys.F10)){Close();return;}
   sender.Add(Commands.Make(Commands.Down,0,0,e.KeyValue));e.Handled=true;
  }else base.OnKeyDown(e);
 }
 protected override void OnKeyUp(KeyEventArgs e){
  if(ReadyForInput()){sender.Add(Commands.Make(Commands.Up,0,0,e.KeyValue));e.Handled=true;}
  else base.OnKeyUp(e);
 }
 void Loop(){
  try{
   while(!ending){
    byte[] data=link.Receive();
    // Allow the host's initial monitor setup to finish, then detect
    // silent Wi-Fi loss using the regular sub-second heartbeat.
    if(canvas==null&&client!=null)client.ReceiveTimeout=6000;
    long started=Stopwatch.GetTimestamp();
    lock(sync){
     if(ending)return;
     Rectangle changedArea;
     Point old=pointer;pointer=Frames.Apply(ref canvas,data,out changedArea);
     bool changed=!changedArea.IsEmpty;
     if(changed){Frames.AddDamage(ref damage,changedArea);decoded++;}
     if((changed||old!=pointer)&&!minimized&&Interlocked.Exchange(ref queued,1)==0)
      BeginInvoke((Action)delegate{Interlocked.Exchange(ref queued,0);if(!ending)Invalidate();});
    }

    byte ack=minimized?(byte)3:Interlocked.Exchange(ref redraw,0)==1?(byte)2:(byte)1;
    meter.Data(data.Length,(Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency);
    link.Send(meter.Reply(ack,(byte)pace.Local));
   }
  }catch(Exception e){
   if(ending)return;
   Interrupted=true;
   Result=e is EndOfStreamException?"Host stopped sharing.":"Display interrupted. "+e.GetBaseException().Message;
   try{BeginInvoke((Action)Close);}catch(InvalidOperationException){}
  }
 }
 internal static Rectangle Fit(Size screen,Size frame,bool safe){
  double k=Math.Min((double)screen.Width/frame.Width,(double)screen.Height/frame.Height)*(safe?0.94:1);
  int w=(int)Math.Round(frame.Width*k),h=(int)Math.Round(frame.Height*k);
  return new Rectangle((screen.Width-w)/2,(screen.Height-h)/2,w,h);
 }
 protected override void OnPaint(PaintEventArgs e){
  long started=Stopwatch.GetTimestamp(),serial;
  Size size;
  Rectangle dst;
  Point cursor;
  lock(sync){
   if(canvas==null){
    e.Graphics.Clear(Color.Black);
    TextRenderer.DrawText(e.Graphics,"Waiting for the display...",Font,ClientRectangle,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    return;
   }
   serial=decoded;size=canvas.Size;cursor=pointer;
   dst=Fit(ClientSize,size,inset);
   if(dst.Width<=0||dst.Height<=0)return;
   if(gpu!=null&&!gpu.Upload(canvas,damage))Renderer(false);
   damage=Rectangle.Empty;
   if(gpu==null){
    if(dst!=ClientRectangle)e.Graphics.Clear(Color.Black);
    if(!Blit.Paint(e.Graphics,canvas,dst)){
     e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Bilinear;
     e.Graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
     e.Graphics.DrawImage(canvas,dst,0,0,size.Width,size.Height,GraphicsUnit.Pixel);
    }
    if(serial!=painted){painted=serial;meter.Painted((Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency);}
    if(cursor.X>=0)Cursors.Arrow.Draw(e.Graphics,new Rectangle(dst.X+cursor.X*dst.Width/size.Width,dst.Y+cursor.Y*dst.Height/size.Height,32,32));
    return;
   }
  }
  if(!gpu.Present(size,dst,ClientSize,cursor))Renderer(false);
  else if(serial!=painted){painted=serial;meter.Painted((Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency);}
 }
}
