using System;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;

using System.IO;
using System.Security.Principal;

sealed class Home:Form {
 const int Port=48628, Beacon=48629;
 static readonly Color Ink=Color.FromArgb(22,40,59),Accent=Color.FromArgb(0,106,95);
 sealed class Peer {
  public string Name,Id;public IPAddress Address;public DateTime Seen;
  public override string ToString(){return Name+"   ·   "+Id.Substring(0,8);}
 }
 sealed class Session {
  public Request R;
  public volatile TcpClient Socket;
  public volatile bool Stop,Ready;
  public bool Gpu,Full;public int Position,Quality;
  public Rectangle Screen;public string Monitor;
  public Meter Stats;
  public StopBar Bar;public Viewer Viewer;
  public override string ToString(){return R.Name+"  ·  "+Device.Label(R.Mode)+(R.Hosting?"  →":"  ←");}
  public void End(){
   Stop=true;
   if(Socket!=null)Socket.Close();
   if(Viewer!=null&&!Viewer.IsDisposed)Viewer.Close();
  }
 }
 sealed class Spare {public MonitorLease Lease;public Rectangle Rect;public DateTime Until;public string Monitor;}
 readonly Devices trust;
 readonly string identity;
 readonly List<Session> sessions=new List<Session>();
 readonly Dictionary<string,Spare> held=new Dictionary<string,Spare>();
 readonly Dictionary<string,DateTime> next=new Dictionary<string,DateTime>();
 readonly Dictionary<string,int> attempts=new Dictionary<string,int>();
 readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=500};
 readonly NotifyIcon tray=new NotifyIcon();
 readonly ComboBox peers=new ComboBox(),saved=new ComboBox(),active=new ComboBox(),quality=new ComboBox(),side=new ComboBox(),screens=new ComboBox();
 readonly Label status=new Label(),stats=new Label(),group=new Label(),rights=new Label();
 readonly CheckBox remember=new CheckBox(),gpu=new CheckBox(),startup=new CheckBox();
 Button direct,record,pause;
 Process radio;Form prompt;
 volatile bool closing;
 volatile bool available;
 bool editing,starting,locked;
 int handshakes;
 public Home(bool minimized=false,bool test=false,string testFolder=null){
  starting=minimized;trust=new Devices(test?(testFolder??Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))):Devices.Root);
  identity=test?new string('A',64):Pair.LocalId();
  SuspendLayout();
  AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
  Font=new Font("Segoe UI",10);ForeColor=Ink;BackColor=Color.FromArgb(240,245,248);
  Text="Connection  •  2.0";StartPosition=FormStartPosition.CenterScreen;AutoScroll=true;
  ClientSize=new Size(770,648);MinimumSize=new Size(500,350);
  Caption("Connection",22,12,255,38,19,true);
  Caption(Environment.MachineName+"  ·  "+identity.Substring(0,8)+"   /   Local only",24,54,434,26,10,false);
  Set(startup,"Start in tray at Windows sign-in",473,14,278,30);
  startup.Checked=!test&&StartOption.Enabled;
  startup.Click+=delegate{try{StartOption.Enabled=startup.Checked;}catch(Exception e){startup.Checked=!startup.Checked;Notice(e.Message);}};
  Btn("Minimize to tray",567,49,180,32,()=>Hide());
  Section("Nearby computers",24,91);Section("Sharing from this PC",400,91);
  List(peers,24,122,345);
  Set(remember,"Remember PC and auto-reconnect extension",24,156,350,26);remember.Checked=true;
  Set(gpu,"GPU display when available",24,182,340,26);gpu.Checked=true;
  var extend=Btn("Use this PC as a second screen",24,214,345,37,()=>Dial(Access.Extend,false,null));
  extend.BackColor=Accent;extend.ForeColor=Color.White;
  Btn("View screen",24,258,162,38,()=>Dial(Access.View,false,null));
  Btn("Remote control",193,258,176,38,()=>Dial(Access.Control,false,null));
  List(quality,400,122,347,"720p  /  Low CPU","1080p  /  Adaptive","1080p  /  CPU capture");
  quality.SelectedIndex=Performance.Fast?1:0;
  List(side,400,161,347,"Extend  /  Windows layout","Extend  /  Right","Extend  /  Left","Extend  /  Above","Extend  /  Below");
  List(screens,400,200,347);RefreshScreens();
  screens.DropDown+=delegate{RefreshScreens();};
  Caption("Choose which monitor others may view or control. Only the extra display reconnects automatically.",400,239,350,60,10,false);
  Set(status,"Ready for requests. Choose a nearby PC to connect.",24,306,723,46);
  status.ForeColor=Accent;status.BackColor=Color.White;status.Padding=new Padding(8,4,4,0);
  Section("Active sessions",24,361);Section("Trusted devices",400,361);
  List(active,24,394,345);List(saved,400,394,347);
  Set(stats,"No session yet",24,428,350,86);stats.Font=new Font("Consolas",9);
  Set(rights,"",400,427,350,46);
  Btn("Stop",24,515,100,37,StopSelected);
  record=Btn("Record CSV",129,515,125,37,ToggleRecording);
  Btn("Logs",259,515,110,37,delegate{try{Directory.CreateDirectory(Meter.Folder);Process.Start("explorer.exe","\""+Meter.Folder+"\"");}catch(Exception e){Notice(e.Message);}});
  Btn("Permissions",400,477,164,35,Permissions);
  pause=Btn("Pause",570,477,177,35,Pause);
  Btn("Forget device",400,517,164,35,()=>Forget(false));
  Btn("Forget all",570,517,177,35,()=>Forget(true));
  direct=Btn("Start Wi-Fi Direct",24,569,200,38,Group);
  Btn("Join Wi-Fi network",231,569,188,38,()=>Process.Start("ms-availablenetworks:"));
  Btn("Quit Connection",570,569,177,38,Close);
  Set(group,"Same Wi-Fi or Ethernet? No extra setup needed.",24,611,723,37);
  saved.SelectedIndexChanged+=delegate{ShowRights();};
  active.SelectedIndexChanged+=delegate{UpdateStats();};
  LoadSaved(null);UpdateStats();
  KeyPreview=true;KeyDown+=delegate(object o,KeyEventArgs e){
   if(e.Control&&e.KeyCode==Keys.Q)Close();if(e.KeyCode==Keys.F9)ToggleRecording();
  };
  Resize+=delegate{if(!test&&WindowState==FormWindowState.Minimized)Hide();};
  if(!test){
   tray.Icon=SystemIcons.Application;tray.Text="Connection 2.0 • Local display";tray.Visible=true;
   var menu=new ContextMenuStrip();
   menu.Items.Add("Open Connection",null,delegate{RestoreHome();});
   menu.Items.Add("Pause extensions and disconnect",null,delegate{PauseAll();});
   menu.Items.Add("Quit",null,delegate{Close();});
   tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate{RestoreHome();};
   Shown+=delegate{
    if(starting)Hide();
    available=Interactive.Ready();
    clock.Tick+=delegate{Tick();};clock.Start();
    Microsoft.Win32.SystemEvents.SessionSwitch+=Switch;
    new Thread(Listen){IsBackground=true}.Start();
   };
  }
  FormClosing+=delegate(object o,FormClosingEventArgs e){
   if(!closing){
    closing=true;clock.Stop();StopGroup();
    if(!test)Microsoft.Win32.SystemEvents.SessionSwitch-=Switch;
    if(prompt!=null)prompt.Close();
    foreach(var session in sessions.ToArray())session.End();
    ReleaseHeld(null);
   }
   if(sessions.Count>0)e.Cancel=true;
  };
  FormClosed+=delegate{tray.Visible=false;tray.Dispose();clock.Dispose();};
  ResumeLayout(true);
 }
 void Set(Control c,string label,int x,int y,int width,int h){
  c.SetBounds(x,y,width,h);c.Text=label;Controls.Add(c);
 }
 void Caption(string t,int x,int y,int w,int h,int size,bool bold){
  Set(new Label{Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)},t,x,y,w,h);
 }
 void Section(string t,int x,int y){Caption(t,x,y,346,30,12,true);}
 void List(ComboBox c,int x,int y,int w,params string[] options){
  c.DropDownStyle=ComboBoxStyle.DropDownList;Set(c,"",x,y,w,32);
  if(options.Length!=0){c.Items.AddRange(options);c.SelectedIndex=0;}
 }
 Button Btn(string t,int x,int y,int w,int h,Action callback){
  var b=new Button{FlatStyle=FlatStyle.Flat,BackColor=Color.White,Cursor=Cursors.Hand};
  b.FlatAppearance.BorderSize=0;Set(b,t,x,y,w,h);b.Click+=delegate{callback();};return b;
 }
 void RestoreHome(){Show();WindowState=FormWindowState.Normal;Activate();}
 void Notice(string text){status.Text=text;}
 void UI(Action f){try{BeginInvoke(f);}catch(InvalidOperationException){}}
 void RefreshScreens(){
  string prior=screens.SelectedItem as string;
  screens.Items.Clear();
  foreach(var screen in Screen.AllScreens.OrderByDescending(x=>x.Primary))
   screens.Items.Add("Share  /  "+screen.DeviceName+"   "+screen.Bounds.Width+" × "+screen.Bounds.Height+(screen.Primary?"   Main":""));
  if(prior!=null&&screens.Items.Contains(prior))screens.SelectedItem=prior;
  else if(prior==null&&screens.Items.Count>0)screens.SelectedIndex=0;
 }
 void UpdateStats(){
  var s=active.SelectedItem as Session;
  var m=s==null?null:s.Stats;
  stats.Text=m==null?(s==null?"No active sessions":"Connecting…"):m.Text;
  record.Enabled=m!=null;record.Text=m!=null&&m.Logging?"Stop CSV":"Record CSV";
 }
 void ToggleRecording(){
  var s=active.SelectedItem as Session;if(s==null||s.Stats==null)return;
  try{s.Stats.ToggleLog();UpdateStats();}catch(Exception e){Notice(e.Message);}
 }
 void LoadSaved(string id){
  if(id==null&&saved.SelectedItem!=null)id=((Device)saved.SelectedItem).Id;
  saved.Items.Clear();
  foreach(var d in trust.All()){saved.Items.Add(d);if(d.Id==id)saved.SelectedItem=d;}
  if(saved.SelectedIndex<0&&saved.Items.Count>0)saved.SelectedIndex=0;
  ShowRights();
 }
 void ShowRights(){
  var d=saved.SelectedItem as Device;
  rights.Text=d==null?"No trusted computers.":("Allowed here: "+d.Grant+"\n"+(d.Paused?"Paused":d.Auto?"Auto-receive extended screen":"Ready for requests"));
  pause.Text=d!=null&&d.Paused?"Resume":"Pause";
 }
 void StopSelected(){
  var s=active.SelectedItem as Session;if(s==null)return;
  if(s.R.Mode==Access.Extend)SetPaused(s.R.Peer,true);
  s.End();
 }
 void Pause(){
  var d=saved.SelectedItem as Device;if(d==null)return;
  SetPaused(d.Id,!d.Paused);
 }
 void SetPaused(string id,bool paused){
  var d=trust.Get(id);
  if(d!=null)try{
   trust.Change(id,d.Name,trust.Revision,x=>x.Paused=paused);
   LoadSaved(id);next.Remove(id);
   Notice(paused?"Automatic extension paused. Choose Resume to reconnect.":"Automatic extension enabled.");
  }catch(Exception e){Notice(e.Message);}
  if(paused){
   foreach(var s in sessions.Where(x=>x.R.Peer==id&&x.R.Mode==Access.Extend).ToArray())s.End();
   ReleaseHeld(id);
  }
 }
 void PauseAll(){
  foreach(var d in trust.All())SetPaused(d.Id,true);
  foreach(var s in sessions.ToArray())s.End();
  RestoreHome();Notice("Disconnected. Automatic extension paused.");
 }
 void Forget(bool all){
  var d=saved.SelectedItem as Device;if(!all&&d==null)return;
  string who=all?"all saved PCs":d.ToString();
  if(MessageBox.Show(this,"Disconnect and revoke access for "+who+"?","Forget trusted devices",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  Revoke(all?null:d.Id,null);
 }
 void Revoke(string id,Access? keep){
  foreach(var s in sessions.Where(x=>id==null||x.R.Peer==id).ToArray())s.End();
  ReleaseHeld(id);
  try{trust.Revoke(id,keep);Notice(keep.HasValue?"Permissions updated.":"Trust revoked. A new pairing is required.");}
  catch(Exception e){Notice("Could not save revocation. Quit and check storage. "+e.Message);}
  LoadSaved(id);
 }
 void Permissions(){
  var d=saved.SelectedItem as Device;if(d==null||editing)return;
  if(sessions.Any(x=>x.R.Hosting&&x.R.Mode==Access.Control)){Notice("End control before editing permissions.");return;}
  using(var form=Dialog("Permissions · "+d.Name,338)){
   var checks=Choices(form,d.Grant,78);
   form.Controls.Add(new Label{Text="Verify "+d+" on the other PC before granting access here. Changes end this device’s session.",Bounds=new Rectangle(20,14,440,60)});
   var location=new ComboBox{Bounds=new Rectangle(20,180,435,30),DropDownStyle=ComboBoxStyle.DropDownList};
   location.Items.AddRange(side.Items.Cast<object>().ToArray());location.SelectedIndex=d.Position;form.Controls.Add(location);
   var profile=new ComboBox{Bounds=new Rectangle(20,220,435,30),DropDownStyle=ComboBoxStyle.DropDownList};
   profile.Items.AddRange(quality.Items.Cast<object>().ToArray());profile.SelectedIndex=d.Quality;form.Controls.Add(profile);
   Buttons(form,"Save",273);editing=true;
   try{
    if(form.ShowDialog(this)!=DialogResult.OK)return;
    Revoke(d.Id,Selected(checks));
    if(trust.Get(d.Id)!=null)trust.Change(d.Id,d.Name,trust.Revision,x=>{x.Position=location.SelectedIndex;x.Quality=profile.SelectedIndex;});
    LoadSaved(d.Id);
   }catch(Exception e){Notice(e.Message);}finally{editing=false;}
  }
 }
 Form Dialog(string title,int height){
  return new Form{Text=title,Font=Font,ClientSize=new Size(480,height),StartPosition=FormStartPosition.CenterScreen,
   FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,AutoScaleMode=AutoScaleMode.Dpi};
 }
 CheckBox[] Choices(Form f,Access start,int top){
  return new[]{Access.Extend,Access.View,Access.Control}.Select((a,i)=>{
   var cb=new CheckBox{Text=new[]{"Use an extra display","View my selected monitor","Operate this PC with keyboard and mouse"}[i],Tag=a,
    Bounds=new Rectangle(20,top+31*i,440,29),Checked=(start&a)!=0};
   f.Controls.Add(cb);return cb;
  }).ToArray();
 }
 Access Selected(CheckBox[] choices){
  Access mask=Access.None;foreach(var cb in choices)if(cb.Checked)mask|=(Access)cb.Tag;
  return mask;
 }
 void Buttons(Form f,string yes,int y){
  var no=new Button{Text="Cancel",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(142,y,104,40)};
  f.Controls.Add(no);f.CancelButton=no;
  f.Controls.Add(new Button{Text=yes,DialogResult=DialogResult.OK,Bounds=new Rectangle(258,y,196,40)});
 }
 Access Ask(Request r){
  if(closing||editing||prompt!=null||!available||!Visible||sessions.Any(x=>x.R.Hosting&&x.R.Mode==Access.Control))return Access.None;
  using(var f=Dialog("Connection request",398))
  using(var timeout=new System.Windows.Forms.Timer{Interval=45000}){
   prompt=f;
   f.Controls.Add(new Label{Text=r.Name+" requests "+Device.Label(r.Mode).ToLowerInvariant()+".\nCompare these digits on both PCs before accepting.",Bounds=new Rectangle(20,14,438,54)});
   f.Controls.Add(new Label{Text=r.Code,Font=new Font("Consolas",20,FontStyle.Bold),ForeColor=Accent,Bounds=new Rectangle(19,71,420,44)});
   var old=trust.Get(r.Peer);
   var choices=Choices(f,r.Mode|(old==null?Access.None:old.Grant),120);
   foreach(var c in choices)if((Access)c.Tag==r.Mode||!r.Remember)c.Enabled=false;
   var all=new Button{Text="Accept and trust all three permissions",Bounds=new Rectangle(20,221,433,38),Visible=r.Remember,DialogResult=DialogResult.Yes};
   f.Controls.Add(all);
   f.Controls.Add(new Label{Text=r.Remember?"Trust all includes future viewing and keyboard/mouse control without prompts. Or accept just the checked permissions.":"One session only. No new permissions will be saved.",Bounds=new Rectangle(20,264,440,65)});
   Buttons(f,r.Remember?"Accept checked":"Accept once",332);
   if(r.Remember)f.Controls.Add(new Button{Text="Allow once",Bounds=new Rectangle(20,332,116,40),DialogResult=DialogResult.Retry});
   timeout.Tick+=delegate{f.Close();};timeout.Start();
   try{
    var result=f.ShowDialog(this);
    if(!available||closing)return Access.None;
    if(r.Remember&&result==DialogResult.Yes)return Access.All;
    if(result==DialogResult.Retry){r.Remember=false;return r.Mode;}
    return result==DialogResult.OK?Selected(choices):Access.None;
   }
   finally{prompt=null;}
  }
 }
 void StopGroup(){
  if(radio!=null){try{radio.StandardInput.Close();}catch{}radio=null;}
  direct.Text="Start Wi-Fi Direct";group.Text="Direct group stopped.";
 }
 void Group(){
  if(radio!=null){StopGroup();return;}
  try{
   string script;using(var r=new System.IO.StreamReader(typeof(Home).Assembly.GetManifestResourceStream("Group.ps1")))script=r.ReadToEnd();
   var p=new Process{StartInfo=new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),"-NoProfile -NonInteractive -Command "+'"'+script.Replace("\"","\\\"")+'"'){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true},EnableRaisingEvents=true};
   p.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data!=null)UI(()=>{if(radio==p)group.Text="Network / password\n"+e.Data;});};
   p.Exited+=delegate{UI(()=>{if(radio==p){StopGroup();group.Text="Group unavailable. Check Wi-Fi Direct support and turn off Mobile Hotspot."; }p.Dispose();});};
   radio=p;group.Text="Creating a temporary Wi-Fi group...";direct.Text="Stop Wi-Fi Direct";p.Start();p.BeginOutputReadLine();
  }catch(Exception e){StopGroup();group.Text=e.Message;}
 }
 static IEnumerable<UnicastIPAddressInformation> Interfaces(){
  foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
   if(nic.OperationalStatus!=OperationalStatus.Up||!((nic.NetworkInterfaceType==NetworkInterfaceType.Ethernet && !System.Text.RegularExpressions.Regex.IsMatch(nic.Description,"Virtual|VMware|Hyper-V|TAP-|VPN|Loopback",System.Text.RegularExpressions.RegexOptions.IgnoreCase))||nic.NetworkInterfaceType==NetworkInterfaceType.Wireless80211||nic.Description.IndexOf("Wi-Fi Direct",StringComparison.OrdinalIgnoreCase)>=0))continue;
   foreach(var u in nic.GetIPProperties().UnicastAddresses){
    if(u.Address.AddressFamily!=AddressFamily.InterNetwork||u.IPv4Mask==null)continue;
    try{App.Local(u.Address.ToString());}catch{continue;}yield return u;
   }
  }
 }
 static bool Same(UnicastIPAddressInformation u,IPAddress peer){
  var a=u.Address.GetAddressBytes();var b=peer.GetAddressBytes();var m=u.IPv4Mask.GetAddressBytes();
  return b.Length==4&&!peer.Equals(u.Address)&&Enumerable.Range(0,4).All(i=>((a[i]^b[i])&m[i])==0);
 }
 static byte[] Hello(string id){return Encoding.UTF8.GetBytes("CONNECTION/20 "+id+" "+Environment.MachineName);}
 static Peer Decode(byte[] packet,IPAddress ip){
  if(packet.Length>320)return null;
  var fields=Encoding.UTF8.GetString(packet).Split(' ');
  if(fields.Length!=3||fields[0]!="CONNECTION/20"||fields[1].Length!=64||
     !fields[1].All(Uri.IsHexDigit)||!Pair.ValidName(fields[2]))return null;
  return new Peer{Id=fields[1],Name=fields[2],Address=ip,Seen=DateTime.UtcNow};
 }
 void Advertise(UnicastIPAddressInformation u){
  using(var sock=new UdpClient(new IPEndPoint(u.Address,0))){
   sock.EnableBroadcast=true;sock.Ttl=1;
   var a=u.Address.GetAddressBytes();var mask=u.IPv4Mask.GetAddressBytes();
   for(int i=0;i<4;i++)a[i]|=(byte)~mask[i];
   var b=Hello(identity);sock.Send(b,b.Length,new IPEndPoint(new IPAddress(a),Beacon));
  }
 }
 void Found(Peer p){
  if(closing)return;
  var was=peers.Items.Cast<Peer>().FirstOrDefault(x=>x.Id==p.Id);
  if(was!=null){was.Seen=p.Seen;was.Address=p.Address;return;}
  if(peers.Items.Count>=48)return;
  peers.Items.Add(p);if(peers.SelectedIndex<0)peers.SelectedIndex=0;
 }
 void Listen(){
  while(!closing){
   var listener=new TcpListener(IPAddress.Any,Port);
   try{
    listener.Start(4);
    using(var udp=new UdpClient(Beacon)){
     var due=DateTime.MinValue;var links=new UnicastIPAddressInformation[0];
     while(!closing){
      if(DateTime.UtcNow>=due){
       links=Interfaces().ToArray();due=DateTime.UtcNow.AddSeconds(2);
       foreach(var u in links)try{Advertise(u);}catch(SocketException){}
      }
      if(listener.Pending()){
       var c=listener.AcceptTcpClient();
       var ip=((IPEndPoint)c.Client.RemoteEndPoint).Address;
       if(!links.Any(u=>u.Address.Equals(((IPEndPoint)c.Client.LocalEndPoint).Address)&&Same(u,ip)))c.Close();
       else if(Interlocked.Increment(ref handshakes)>4){Interlocked.Decrement(ref handshakes);c.Close();}
       else RunWorker(new Session{Socket=c,R=new Request{Hosting=true}},null);
      }
      if(!udp.Client.Poll(200000,SelectMode.SelectRead))continue;
      var ep=new IPEndPoint(IPAddress.Any,0);var bytes=udp.Receive(ref ep);
      var p=Decode(bytes,ep.Address);
      if(p!=null&&p.Id!=identity&&links.Any(u=>Same(u,ep.Address)))UI(()=>Found(p));
     }
    }
   }catch(Exception ex){
    string msg=ex is SocketException&&((SocketException)ex).SocketErrorCode==SocketError.AddressAlreadyInUse?
     "Close the older Connection app. Its local port is in use.":ex.Message;
    UI(()=>Notice(msg));Thread.Sleep(2500);
   }finally{listener.Stop();}
  }
 }
 void Switch(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
  UI(()=>{
   switch(e.Reason){
    case Microsoft.Win32.SessionSwitchReason.SessionLock:
    case Microsoft.Win32.SessionSwitchReason.SessionLogoff:
    case Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect:
    case Microsoft.Win32.SessionSwitchReason.RemoteDisconnect:locked=true;SuspendLinks();break;
    case Microsoft.Win32.SessionSwitchReason.SessionUnlock:
    case Microsoft.Win32.SessionSwitchReason.ConsoleConnect:
    case Microsoft.Win32.SessionSwitchReason.RemoteConnect:locked=false;break;
   }
  });
 }
 void SuspendLinks(){
  available=false;
  if(prompt!=null)prompt.Close();
  foreach(var s in sessions.ToArray())s.End();
  ReleaseHeld(null);
 }
 static void DisposeLease(MonitorLease d){try{lock(App.LayoutLock)d.Dispose();}catch(Exception e){Console.Error.WriteLine(e.Message);}}
 void ReleaseHeld(string id){
  foreach(var pair in held.ToArray())if(id==null||pair.Key==id){
   held.Remove(pair.Key);
   var lease=pair.Value.Lease;
   ThreadPool.QueueUserWorkItem(delegate{DisposeLease(lease);});
  }
 }
 internal static int Backoff(int failures){return 1<<Math.Min(4,Math.Max(0,failures-1));}
 void Tick(){
  if(closing)return;
  var now=DateTime.UtcNow;
  foreach(var pair in held.ToArray())if(pair.Value.Until<=now)ReleaseHeld(pair.Key);
  foreach(var p in peers.Items.Cast<Peer>().ToArray())if((now-p.Seen).TotalSeconds>7)peers.Items.Remove(p);
  bool awake=!locked&&Interactive.Ready();
  if(!awake&&available)SuspendLinks();
  available=awake;
  UpdateStats();
  if(!available||editing||prompt!=null)return;
  foreach(var p in peers.Items.Cast<Peer>().ToArray())if(ShouldDial(p.Id,now))Dial(Access.Extend,true,p);
 }
 bool ShouldDial(string id,DateTime now){
  Device d=trust.Get(id);DateTime due;
  return d!=null&&d.Auto&&!d.Paused&&!Busy(id)&&(!next.TryGetValue(id,out due)||due<=now);
 }
 bool Busy(string id){return sessions.Any(x=>x.R.Peer==id);}
 void Dial(Access mode,bool auto,Peer p){
  p=p??peers.SelectedItem as Peer;
  if(p==null){Notice("Open Connection 2.0 on both PCs on the same local network.");return;}
  if(!available||closing){Notice("Unlock the desktop to connect.");return;}
  if(Busy(p.Id)){Notice("Stop the current session with this device before changing modes.");return;}
  var d=trust.Get(p.Id);
  var s=new Session{R=new Request{Expected=p.Id,Peer=p.Id,Name=p.Name,Mode=mode,Automatic=auto,Remember=auto||remember.Checked},
   Gpu=auto&&d!=null?d.Gpu:gpu.Checked,Full=d!=null&&d.Full};
  sessions.Add(s);active.Items.Add(s);active.SelectedItem=s;
  Notice((auto?"Restoring ":"Connecting to ")+p.Name+"…");RunWorker(s,p.Address);
 }
 void RunWorker(Session s,IPAddress ip){
  new Thread(new ThreadStart(delegate{Run(s,ip);})){IsBackground=true}.Start();
 }
 void Connect(Session s,IPAddress ip){
  var u=Interfaces().FirstOrDefault(n=>Same(n,ip));
  if(u==null)throw new IOException("No local route to this PC.");
  var c=new TcpClient(new IPEndPoint(u.Address,0));s.Socket=c;c.Client.Ttl=1;
  if(closing||s.Stop)throw new IOException("Stopped.");
  var pending=c.BeginConnect(ip,Port,null,null);
  using(var handle=pending.AsyncWaitHandle){
   if(!handle.WaitOne(5000))throw new IOException("Host unavailable. Check Wi-Fi and firewall.");
  }
  c.EndConnect(pending);
 }
 // All bookkeeping and trust updates are serialized by the UI thread.
 void Register(Session s){
  var r=s.R;var d=trust.Get(r.Peer);
  if(s.Stop||!available||closing||!Interactive.Ready()||r.Revision!=trust.Revision||editing||
     sessions.Any(x=>x!=s&&x.R.Peer==r.Peer))throw new IOException("Session cancelled or already connected.");
  if(r.Automatic&&(d==null||d.Paused||r.Mode!=Access.Extend||
    (r.Hosting?!d.Allows(Access.Extend,true):!d.Auto)))throw new IOException("Automatic extension paused.");
  if(r.Hosting){
   if(d!=null&&d.Paused&&r.Mode==Access.Extend)throw new IOException("Resume this device before connecting.");
   if(r.Mode!=Access.Extend){
    if(prompt!=null||sessions.Any(x=>x.R.Hosting&&x.R.Mode!=Access.Extend))throw new IOException("End the current sharing session first.");
    string selected=screens.SelectedItem as string;
    var screen=Screen.AllScreens.FirstOrDefault(x=>selected!=null&&selected.StartsWith("Share  /  "+x.DeviceName+"   "));
    if(screen==null)throw new IOException("Select an available monitor to share.");
    s.Screen=screen.Bounds;s.Monitor=screen.DeviceName;
    if(r.Mode==Access.Control&&new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
     throw new IOException("Run Connection as a standard user for remote control.");
   }
   s.Quality=r.Automatic&&d!=null?d.Quality:quality.SelectedIndex;
   s.Position=r.Automatic&&d!=null?d.Position:side.SelectedIndex;
  }
  if(r.Saved&&!r.Automatic){
   trust.Change(r.Peer,r.Name,r.Revision,x=>{
    if(r.Hosting){
     x.Grant=r.Grant;
     if(r.Mode==Access.Extend){x.Quality=s.Quality;x.Position=s.Position;x.Auto=false;}
    }else if(r.Mode==Access.Extend){x.Auto=true;x.Paused=false;x.Gpu=s.Gpu;}
   });
   LoadSaved(r.Peer);
  }
  if(r.Hosting){
   if(r.Mode!=Access.Extend){
    s.Bar=new StopBar(r.Name,r.Mode,s.Screen,()=>s.End());
    s.Bar.Start();
   }
   sessions.Add(s);active.Items.Add(s);active.SelectedItem=s;
  }
  s.Ready=true;
  Notice(r.Name+"  ·  "+Device.Label(r.Mode)+(r.Hosting&&r.Mode!=Access.Extend?"  ·  Ctrl+Shift+F10 stops sharing":""));
 }
 void Run(Session s,IPAddress ip){
  var r=s.R;string message="Session ended.";bool counted=r.Hosting;
  try{
   if(!r.Hosting)Connect(s,ip);
   var c=s.Socket;
   if(closing||s.Stop)return;
   c.Client.Ttl=1;c.NoDelay=true;c.ReceiveTimeout=6000;c.SendTimeout=5000;
   if(!r.Hosting)c.ReceiveTimeout=55000;
   var link=Pair.Open(c.GetStream(),r,trust,
    digits=>UI(()=>{if(!s.Stop&&!s.Ready)Notice("Compare on "+r.Name+"     "+digits+"    •    Waiting for approval");}),
    request=>(Access)Invoke((Func<Access>)(()=>Ask(request))));
   c.ReceiveTimeout=8000;
   Invoke((Action)(()=>Register(s)));
   if(counted){counted=false;Interlocked.Decrement(ref handshakes);}
   if(r.Hosting)Host(s,link);else{
    c.ReceiveTimeout=35000;
    using(var done=new ManualResetEvent(false)){
     Invoke((Action)delegate{
      if(closing||s.Stop){done.Set();return;}
      var viewer=new Viewer(link,c,s.Gpu,r.Mode,r.Name,s.Full);s.Viewer=viewer;s.Stats=viewer.meter;
      viewer.FormClosed+=delegate{
       message=viewer.Result;
       if(!viewer.Interrupted&&!s.Stop&&!closing&&r.Mode==Access.Extend&&r.Saved)SetPausedAfterViewer(s);
       if(viewer.Quit)UI(Close);
       done.Set();
      };
      viewer.Show();
     });
     done.WaitOne();
    }
   }
  }catch(Exception ex){message=ex.GetBaseException().Message;}
  finally{
   if(counted)Interlocked.Decrement(ref handshakes);
   if(s.Socket!=null)s.Socket.Close();
   UI(()=>Finish(s,message));
  }
 }
 void SetPausedAfterViewer(Session s){
  var r=s.R;
  if(trust.Get(r.Peer)==null)return;
  try{trust.Change(r.Peer,r.Name,trust.Revision,d=>d.Paused=true);LoadSaved(r.Peer);}catch(Exception e){Notice(e.Message);}
 }
 void Finish(Session s,string message){
  var r=s.R;
  if(s.Bar!=null)s.Bar.Dispose();
  if(sessions.Remove(s)){
   active.Items.Remove(s);if(active.Items.Count>0&&active.SelectedIndex<0)active.SelectedIndex=0;
   if(!r.Hosting&&r.Mode==Access.Extend&&trust.Get(r.Peer)!=null){
    var prior=trust.Get(r.Peer);
    if(s.Viewer!=null&&r.Saved&&(prior.Gpu!=s.Viewer.Accelerated||prior.Full!=s.Viewer.Full))try{
     trust.Change(r.Peer,r.Name,trust.Revision,d=>{d.Gpu=s.Viewer.Accelerated;d.Full=s.Viewer.Full;});
    }catch(Exception e){message=e.Message;}
    int failures;attempts.TryGetValue(r.Peer,out failures);failures=s.Ready?0:Math.Min(5,failures+1);attempts[r.Peer]=failures;
    next[r.Peer]=DateTime.UtcNow.AddSeconds(Backoff(failures));
   }
   Notice(s.Stop?"Session stopped.":message);
  }else if(!r.Automatic&&!closing)Notice(message);
  if(closing&&sessions.Count==0)Close();
 }
 void Host(Session s,Link link){
  var r=s.R;MonitorLease lease=null;bool running=false;
  try{
   if(r.Mode==Access.Extend){
    Spare old=null;
    Invoke((Action)delegate{
     if(held.TryGetValue(r.Peer,out old))held.Remove(r.Peer);
    });
    if(old!=null){
     if(r.Automatic&&MonitorLease.Screens().Contains(old.Rect)&&App.Device(old.Rect)==old.Monitor){
      lease=old.Lease;s.Screen=old.Rect;s.Monitor=old.Monitor;
     }else DisposeLease(old.Lease);
    }
    if(lease==null){
     lease=new MonitorLease();
     lock(App.LayoutLock){
      if(s.Stop||closing)return;
      s.Screen=App.Place(App.Small(lease.Start(),s.Quality==0?1280:1920),s.Position);
      s.Monitor=App.Device(s.Screen);
     }
    }
   }
   if(s.Stop||closing||!Interactive.Ready()||App.Device(s.Screen)!=s.Monitor)return;
   s.Stats=new Meter(s.Socket,false);
   using(var control=r.Mode==Access.Control?new RemoteInput(s.Screen,()=>!s.Stop&&!closing&&available):null){
    running=true;
    Action<byte[]> input=control==null?null:new Action<byte[]>(control.Apply);
    App.StreamDesktop(link,s.Screen,0,s.Quality==0?1280:1920,null,s.Quality==1,s.Stats,
     ()=>s.Stop||closing||!available||!Interactive.DefaultDesktop(),input);
   }
  }finally{
   if(lease!=null){
    try{
     if(r.Saved&&running&&!closing&&!s.Stop)Invoke((Action)delegate{
      if(closing||s.Stop||!available||trust.Get(r.Peer)==null)return;
      held[r.Peer]=new Spare{Rect=s.Screen,Monitor=s.Monitor,Lease=lease,Until=DateTime.UtcNow.AddSeconds(10)};
      lease=null;
     });
    }finally{if(lease!=null)DisposeLease(lease);}
   }
  }
 }
 static void CheckManager(string id){
  if(!Interactive.Ready())throw new IOException("Unlock Windows for the session test.");
  var folder=Path.Combine(Path.GetTempPath(),"ConnectionManager-"+Guid.NewGuid().ToString("N"));
  try{
   using(var h=new Home(false,true,folder)){
    h.available=true;
    var s=new Session{R=new Request{Mode=Access.Extend,Peer=id,Name="Test-PC",Saved=true},Gpu=true};
    h.sessions.Add(s);h.active.Items.Add(s);h.Register(s);
    if(h.ShouldDial(id,DateTime.MaxValue))throw new Exception("Duplicate session");
    h.Finish(s,"network interrupted");
    if(h.ShouldDial(id,DateTime.UtcNow)||!h.ShouldDial(id,DateTime.UtcNow.AddSeconds(2)))throw new Exception("Retry schedule");
    h.SetPaused(id,true);
   }
   using(var h=new Home(false,true,folder)){
    h.available=true;
    if(h.ShouldDial(id,DateTime.MaxValue))throw new Exception("Pause lost after restart");
    h.SetPaused(id,false);
    if(!h.ShouldDial(id,DateTime.UtcNow))throw new Exception("Unable to resume");
    var s=new Session{R=new Request{Mode=Access.Extend,Peer=id,Name="Test-PC",Saved=true,Automatic=true}};
    h.sessions.Add(s);h.active.Items.Add(s);h.Register(s);
    h.Revoke(id,null);
    if(!s.Stop||h.trust.Get(id)!=null)throw new Exception("Live revocation failed");
    h.Finish(s,"revoked");
    if(h.ShouldDial(id,DateTime.MaxValue))throw new Exception("Revoked session reconnected");
   }
   Console.WriteLine("Session manager retry, duplicate suppression, saved pause, resume and active revoke passed.");
  }finally{
   if(Directory.Exists(folder)){File.Delete(Path.Combine(folder,"devices.dat"));Directory.Delete(folder);}
  }
 }
 public static void Check(){
  Console.WriteLine("Interactive desktop available: "+Interactive.Ready());
  var id=new string('A',64);
  using(var u=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))using(var v=new UdpClient()){
   u.Client.ReceiveTimeout=2000;var b=Hello(id);v.Send(b,b.Length,(IPEndPoint)u.Client.LocalEndPoint);var p=new IPEndPoint(IPAddress.Any,0);
   var peer=Decode(u.Receive(ref p),IPAddress.Loopback);
   if(peer==null||peer.Name!=Environment.MachineName||peer.Id!=id||Decode(new byte[4],p.Address)!=null)throw new Exception("Invalid discovery");
   using(var home=new Home(false,true)){
    home.Opacity=0;home.Show();Application.DoEvents();home.Found(peer);home.Found(peer);
    if(home.peers.Items.Count!=1||home.screens.Items.Count<1||home.Controls.Count<20)throw new Exception("Missing connection controls.");
    if(typeof(Home).Assembly.GetName().Name=="RenderCheck"){
     using(var shot=new Bitmap(home.Width,home.Height)){
      home.DrawToBitmap(shot,new Rectangle(Point.Empty,home.Size));
      Directory.CreateDirectory("obj");shot.Save("obj/home.png");
     }
    }
    home.Close();
   }
  }
  CheckManager(id);
  Console.WriteLine("Beacon, duplicate suppression, local displays and UI passed.");
 }
}
