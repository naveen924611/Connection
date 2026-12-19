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

class Home:Form {
 const int Port=48628, Beacon=48629;
 static readonly Color Ink=Color.FromArgb(22,40,59), Accent=Color.FromArgb(0,106,95);
 Button host,receive,action,direct,extra,record;
 ComboBox side;
 int placement;
 volatile Meter telemetry;
 readonly System.Windows.Forms.Timer report=new System.Windows.Forms.Timer{Interval=500};
 void ToggleRecording(){
  var m=telemetry;if(m==null)return;
  try{m.ToggleLog();record.Text=m.Logging?"Stop CSV":"Record CSV";}
  catch(Exception ex){status.Text=ex.Message;}
 }
 static void Extra(){
  var thread=new Thread(delegate(){Application.Run(new Home());});
  thread.SetApartmentState(ApartmentState.STA);thread.Start();
 }
 CheckBox remember,accelerate;Button forget;Label code;ComboBox devices,quality;int target;bool captureGpu;Label hint,status,group;
 Process radio;
 volatile bool cancel;
 bool busy,hosting,closing;
 TcpClient connection;
 Dictionary<IPAddress,DateTime> seen=new Dictionary<IPAddress,DateTime>();
 class Peer {
  public IPAddress Address;public string Name;
  public override string ToString(){return Name;}
 }
 T Add<T>(T control,int x,int y,int w,int h,string text) where T:Control{
  control.SetBounds(x,y,w,h);control.Text=text;Controls.Add(control);return control;
 }
 Label Caption(string text,int y,int size,bool bold){
  return Add(new Label{Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)},28,y,476,44,text);
 }
 Button Btn(string text,int x,int y,int width,Action click){
  var b=Add(new Button{FlatStyle=FlatStyle.Flat,BackColor=Color.White,Cursor=Cursors.Hand},x,y,width,42,text);
  b.FlatAppearance.BorderSize=0;b.Click+=delegate{click();};return b;
 }
 public Home(){
  SuspendLayout();
  AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
  Font=new Font("Segoe UI",10);ForeColor=Ink;BackColor=Color.FromArgb(240,245,248);
  Text="Connection  •  1.8";StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;AutoScroll=true;ClientSize=new Size(532,640);
  Caption("Connection",18,20,true);
  Caption("Offline display sharing    /    "+Environment.MachineName,65,10,false);
  host=Btn("Extend this PC",28,106,232,()=>SelectMode(true));
  receive=Btn("Use as second screen",270,106,234,()=>SelectMode(false));
  hint=Caption("",166,10,false);
  hint.Height=28;
  devices=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},28,197,476,30,"");
  remember=Add(new CheckBox{Checked=true},28,198,260,32,"Remember approved devices");
  forget=Btn("Forget all devices",300,192,204,delegate{
   if(MessageBox.Show(this,"Require approval again for every receiver?","Forget trusted devices",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
   try{Pair.Forget();status.Text="Trusted receivers cleared.";}catch(Exception ex){status.Text=ex.Message;}
  });
  accelerate=Add(new CheckBox{Checked=true},28,237,460,34,"Use GPU for display when available");
  code=Add(new Label{Font=new Font("Segoe UI",12,FontStyle.Bold),ForeColor=Accent},28,237,476,36,"");
  quality=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},28,237,476,32,"");
  quality.Items.AddRange(new object[]{"720p   /   Low CPU and bandwidth","1080p   /   Adaptive, GPU capture if supported","1080p   /   CPU capture only"});
  quality.SelectedIndex=Performance.Fast?1:0;
  side=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},28,274,476,32,"");
  side.Items.AddRange(new object[]{"Position / Windows layout","Right of main screen","Left of main screen","Above main screen","Below main screen"});
  side.SelectedIndex=0;
  action=Btn("",28,316,476,Toggle);action.BackColor=Ink;action.ForeColor=Color.White;
  status=Caption("",370,10,false);status.Height=86;status.Font=new Font("Consolas",10);
  extra=Btn("+ Add screen",28,466,148,Extra);extra.Enabled=false;
  record=Btn("Record CSV",187,466,148,ToggleRecording);record.Enabled=false;
  Btn("Open logs",346,466,158,delegate{
   try{System.IO.Directory.CreateDirectory(Meter.Folder);Process.Start("explorer.exe","\""+Meter.Folder+"\"");}catch(Exception e){status.Text=e.Message;}
  });
  report.Tick+=delegate{var m=telemetry;if(m!=null&&!cancel)status.Text=m.Text;};
  FormClosed+=delegate{report.Dispose();};
  direct=Btn("Start Wi-Fi Direct",28,524,230,()=>Group());
  Btn("Join Wi-Fi network",270,524,234,()=>Process.Start("ms-availablenetworks:"));
  group=Caption("Already on the same Wi-Fi? No extra setup needed.",580,10,false);
  MinimumSize=new Size(530,360);
  FormClosing+=delegate(object s,FormClosingEventArgs e){StopGroup();if(busy){e.Cancel=true;closing=true;Stop();}};
  Shown+=delegate{SelectMode(true);};
  foreach(var item in new Control[]{hint,devices,quality,code,action,status,group})item.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  ResumeLayout(true);
  KeyPreview=true;KeyDown+=delegate(object s,KeyEventArgs e){if(e.Control&&e.KeyCode==Keys.Q)Close();if(e.KeyCode==Keys.F9)ToggleRecording();};
 }
 void UI(Action f){try{BeginInvoke(f);}catch(InvalidOperationException){}}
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
 void SelectMode(bool h){
  if(busy)return;
  hosting=h;host.BackColor=h?Accent:Color.White;host.ForeColor=h?Color.White:Ink;
  receive.BackColor=h?Color.White:Accent;receive.ForeColor=h?Ink:Color.White;
  devices.Visible=accelerate.Visible=!h;code.Visible=false;quality.Visible=side.Visible=h;remember.Visible=forget.Visible=h;code.Text="";
  hint.Text=h?"Approve new receivers here when they request access.":"Select a computer, then choose Connect.";
  action.Text=h?"Start sharing":"Find nearby computers";
  status.Text=h?"Only a paired receiver can view your extra desktop.":"Connect both computers to the same wireless network.";
  if(!h)Toggle();
 }
 void Stop(){cancel=true;action.Enabled=false;status.Text="Stopping...";if(connection!=null)connection.Close();}
 volatile Peer selected;
 void Toggle(){
  if(busy){
   if(hosting||!devices.Enabled){Stop();return;}
   if(devices.SelectedItem==null){status.Text="No host yet. Start sharing on the other computer.";return;}
   accelerate.Visible=false;code.Visible=true;devices.Enabled=false;action.Text="Cancel";selected=(Peer)devices.SelectedItem;return;
  }
  busy=true;cancel=false;placement=side.SelectedIndex;side.Enabled=false;selected=null;devices.Items.Clear();seen.Clear();
  captureGpu=quality.SelectedIndex==1;target=quality.SelectedIndex==0?1280:1920;quality.Enabled=remember.Enabled=forget.Enabled=false;saveTrust=remember.Checked;
  host.Enabled=receive.Enabled=false;
  action.Text=hosting?"Stop sharing":"Connect";status.Text=hosting?"Waiting for a paired screen...":"Looking for hosts on Wi-Fi...";
  if(!hosting){host.Enabled=true;host.Text="Cancel search";host.Click+=CancelSearch;}
  new Thread(Run){IsBackground=true}.Start();
 }
 void CancelSearch(object sender,EventArgs e){if(busy&&!hosting)Stop();}
 bool saveTrust;
 bool Ask(string name,string digits){
  return (bool)Invoke((Func<bool>)delegate{
   if(cancel)return false;
   using(var prompt=new Form{Text="Connection request",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(420,210),Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false})
   using(var timeout=new System.Windows.Forms.Timer{Interval=45000}){
    prompt.Controls.Add(new Label{Text=name+" wants to view your extended desktop.\nAccept only if this number matches on both PCs.",Bounds=new Rectangle(20,18,382,58)});
    prompt.Controls.Add(new Label{Text=digits,Font=new Font("Consolas",22,FontStyle.Bold),ForeColor=Accent,Bounds=new Rectangle(20,80,360,52)});
    var no=new Button{Text="Decline",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(137,150,120,40)};
    var yes=new Button{Text="Accept",DialogResult=DialogResult.OK,Bounds=new Rectangle(268,150,130,40)};
    prompt.Controls.AddRange(new Control[]{no,yes});prompt.CancelButton=no;
    timeout.Tick+=delegate{prompt.Close();};timeout.Start();return prompt.ShowDialog(this)==DialogResult.OK;
   }
  });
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
 static byte[] Hello(){return Encoding.UTF8.GetBytes("CONNECTION/7 "+Environment.MachineName);}
 static string Decode(byte[] b){
  string s=Encoding.UTF8.GetString(b);
  return b.Length<=128&&s.StartsWith("CONNECTION/7 ",StringComparison.Ordinal)&&s.Length>13&&s.Skip(13).All(c=>char.IsLetterOrDigit(c)||c=='-'||c=='_')?s.Substring(13):null;
 }
 static void Advertise(UnicastIPAddressInformation u){
  using(var sock=new UdpClient(new IPEndPoint(u.Address,0))){
   sock.EnableBroadcast=true;sock.Ttl=1;
   var a=u.Address.GetAddressBytes();var mask=u.IPv4Mask.GetAddressBytes();
   for(int i=0;i<4;i++)a[i]|=(byte)~mask[i];
   var b=Hello();sock.Send(b,b.Length,new IPEndPoint(new IPAddress(a),Beacon));
  }
 }
 TcpClient Wait(){
  var listener=new TcpListener(IPAddress.Any,Port);
  try{listener.Start(3);}catch(SocketException e){
   if(e.SocketErrorCode==SocketError.AddressAlreadyInUse)throw new InvalidOperationException("Connect the waiting screen before starting the next one.");
   throw;
  }
  try{
   while(!cancel){
    var links=Interfaces().ToArray();int sent=0;
    foreach(var u in links)try{Advertise(u);sent++;}catch(SocketException){}
    UI(()=>status.Text=sent>0?"Visible locally as "+Environment.MachineName+" • Waiting for receiver":"Waiting for an active private network link...");
    if(!listener.Server.Poll(1000000,System.Net.Sockets.SelectMode.SelectRead))continue;
    var c=listener.AcceptTcpClient();var remote=((IPEndPoint)c.Client.RemoteEndPoint).Address;
    if(links.Any(u=>u.Address.Equals(((IPEndPoint)c.Client.LocalEndPoint).Address)&&Same(u,remote)))return c;
    c.Close();
   }
   return null;
  }finally{listener.Stop();}
 }
 TcpClient Search(){
  using(var udp=new UdpClient(Beacon)){
   udp.Client.ReceiveTimeout=500;
   var next=DateTime.MinValue;UnicastIPAddressInformation[] links=null;
   while(!cancel&&selected==null){
    if(DateTime.UtcNow>=next){
     links=Interfaces().ToArray();next=DateTime.UtcNow.AddSeconds(2);
     UI(()=>{foreach(var item in devices.Items.Cast<Peer>().ToArray())if((DateTime.UtcNow-seen[item.Address]).TotalSeconds>5){devices.Items.Remove(item);seen.Remove(item.Address);}
      if(devices.Items.Count==0)status.Text="Searching... Start sharing on the host. Check Wi-Fi and firewall.";});
    }
    var ep=new IPEndPoint(IPAddress.Any,0);byte[] b;
    try{b=udp.Receive(ref ep);}catch(SocketException e){if(e.SocketErrorCode==SocketError.TimedOut)continue;throw;}
    var name=Decode(b);if(name==null||!links.Any(u=>Same(u,ep.Address)))continue;
    UI(()=>{if(!seen.ContainsKey(ep.Address)&&seen.Count<32){devices.Items.Add(new Peer{Address=ep.Address,Name=name});if(devices.SelectedIndex<0)devices.SelectedIndex=0;}
     if(seen.Count<32||seen.ContainsKey(ep.Address))seen[ep.Address]=DateTime.UtcNow;status.Text="Host found. Choose Connect to request access.";});
   }
  }
  if(cancel)return null;
  var target=selected.Address;var nic=Interfaces().First(u=>Same(u,target));
  var c=new TcpClient(new IPEndPoint(nic.Address,0));connection=c;c.Client.Ttl=1;if(cancel){c.Close();return null;}var pending=c.BeginConnect(target,Port,null,null);if(!pending.AsyncWaitHandle.WaitOne(6000))throw new TimeoutException("Host unavailable. Check Wi-Fi and firewall.");c.EndConnect(pending);return c;
 }
 void Run(){
  string result="Session ended.";
  try{
   using(var c=hosting?Wait():Search()){
    connection=c;if(cancel||c==null)return;
    c.Client.Ttl=1;c.NoDelay=true;c.ReceiveTimeout=5000;c.SendTimeout=5000;
    UI(()=>status.Text="Verifying device identity...");
    c.ReceiveTimeout=60000;var link=Pair.Open(c.GetStream(),hosting,hosting?null:selected.Name,s=>UI(()=>{code.Text="Compare on host    "+s;status.Text="Waiting for host approval...";}),Ask,saveTrust);c.ReceiveTimeout=30000;
    if(cancel)return;
    if(hosting){
     UI(()=>{code.Text="";status.Text="Preparing the extended desktop...";});
     using(var d=new MonitorLease()){
      Rectangle rect;
      lock(App.LayoutLock){rect=App.Place(App.Small(d.Start(),target),placement);}
      if(cancel)return;
      telemetry=new Meter(c,false);
      UI(()=>{status.Text="Measuring...";record.Enabled=extra.Enabled=true;report.Start();});
      App.StreamDesktop(link,rect,0,target,null,captureGpu,telemetry,()=>cancel);
     }
    }else Invoke((Action)delegate{if(!cancel)using(var v=new Viewer(link,c,accelerate.Checked)){Hide();try{v.ShowDialog();closing=v.Quit;result=v.Result;}finally{if(!closing)Show();}}});
   }
  }catch(Exception e){result=e is System.IO.EndOfStreamException?"Peer disconnected. Restart sharing to reconnect.":e.Message;}
  finally{
   if(connection!=null)connection.Close();connection=null;
   telemetry=null;
   UI(()=>{report.Stop();record.Enabled=extra.Enabled=false;record.Text="Record CSV";side.Enabled=true;busy=false;host.Click-=CancelSearch;host.Text="Extend this PC";host.Enabled=receive.Enabled=devices.Enabled=quality.Enabled=remember.Enabled=forget.Enabled=action.Enabled=true;
    SelectMode(true);status.Text=cancel?"Stopped.":result;if(closing)Close();});
  }
 }
 public static void Check(){
  using(var u=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))using(var v=new UdpClient()){
   u.Client.ReceiveTimeout=2000;var b=Hello();v.Send(b,b.Length,(IPEndPoint)u.Client.LocalEndPoint);var p=new IPEndPoint(IPAddress.Any,0);
   if(Decode(u.Receive(ref p))!=Environment.MachineName||Decode(new byte[4])!=null)throw new Exception("Invalid discovery");
   using(var home=new Home()){home.Opacity=0;home.Show();Application.DoEvents();
    if(home.Controls.Count<10||home.devices.Visible||home.action.Text!="Start sharing")throw new Exception("Host view missing");
    home.receive.PerformClick();Application.DoEvents();
    if(!home.devices.Visible||home.hosting||!home.busy)throw new Exception("Search failed");
    home.host.PerformClick();
    for(int i=0;i<120&&home.busy;i++){Thread.Sleep(20);Application.DoEvents();}
    if(home.busy||home.status.Text!="Stopped.")throw new Exception("Search cancellation failed: "+home.status.Text);
    home.Close();}Console.WriteLine("Beacon round trip passed. Wireless interfaces: "+Interfaces().Count());
  }
 }
}
