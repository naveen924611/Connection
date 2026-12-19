using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Security.Cryptography;

[Flags] enum Access:byte {None=0,Extend=1,View=2,Control=4,All=7}

sealed class Device {
 public string Id,Name;
 public Access Grant;
 public bool Auto,Paused,Full,Gpu=true;
 public int Position,Quality=Performance.Fast?1:0;
 public Device Copy(){return (Device)MemberwiseClone();}
 public override string ToString(){return Name+"   ·   "+Id.Substring(0,8);}
 public static string Label(Access mode){
  return mode==Access.Extend?"Extended display":mode==Access.View?"Screen sharing":mode==Access.Control?"Remote control":"No access";
 }
 public bool Allows(Access mode,bool automatic){
  return (mode==Access.Extend||mode==Access.View||mode==Access.Control)&&
   (Grant&mode)==mode&&(!automatic||mode==Access.Extend&&!Paused);
 }
}

sealed class Devices {
 public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Connection","v4");
 readonly string file;
 readonly Dictionary<string,Device> items=new Dictionary<string,Device>();
 int revision;
 public int Revision {get{lock(items)return revision;}}
 public Devices(string folder){
  file=Path.Combine(folder,"devices.dat");
  if(!File.Exists(file))return;
  var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
  using(var r=new BinaryReader(new MemoryStream(bytes))){
   if(r.ReadInt32()!=2)throw new IOException("Unknown device list format");
   int n=r.ReadInt32();if(n<0||n>128)throw new IOException("Invalid device list");
   for(int i=0;i<n;i++){
    var d=new Device{Id=r.ReadString(),Name=r.ReadString(),Grant=(Access)r.ReadByte(),Auto=r.ReadBoolean(),
     Paused=r.ReadBoolean(),Full=r.ReadBoolean(),Gpu=r.ReadBoolean(),Position=r.ReadByte(),Quality=r.ReadByte()};
    if(d.Id.Length!=64||!d.Id.All(Uri.IsHexDigit)||!Pair.ValidName(d.Name)||(byte)d.Grant>7||d.Position>4||d.Quality>2)throw new IOException("Invalid saved device");
    items.Add(d.Id,d);
   }
  }
 }
 public Device Get(string id){lock(items){Device d;return id!=null&&items.TryGetValue(id,out d)?d.Copy():null;}}
 public Device[] All(){lock(items)return items.Values.Select(d=>d.Copy()).OrderBy(d=>d.Name).ToArray();}
 void Write(){
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
   w.Write(2);w.Write(items.Count);
   foreach(var d in items.Values){
    w.Write(d.Id);w.Write(d.Name);w.Write((byte)d.Grant);w.Write(d.Auto);w.Write(d.Paused);
    w.Write(d.Full);w.Write(d.Gpu);w.Write((byte)d.Position);w.Write((byte)d.Quality);
   }
   w.Flush();
   var temp=file+"."+Guid.NewGuid().ToString("N");
   try{
    File.WriteAllBytes(temp,ProtectedData.Protect(ms.ToArray(),null,DataProtectionScope.CurrentUser));
    if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
 }
 // All permission reductions invalidate outstanding consent decisions.
 public void Change(string id,string name,int expected,Action<Device> update){
  lock(items){
   if(expected!=revision)throw new IOException("Trust settings changed. Connect again.");
   var old=Get(id);
   if(old==null&&items.Count>=128)throw new IOException("Forget an unused device first.");
   var d=old==null?new Device{Id=id,Name=name}:old.Copy();
   d.Name=name;update(d);items[id]=d;
   try{Write();}catch{if(old==null)items.Remove(id);else items[id]=old;throw;}
  }
 }
 public void Revoke(string id,Access? keep=null){
  lock(items){
   revision++;
   if(id==null)items.Clear();
   else if(!keep.HasValue)items.Remove(id);
   else if(items.ContainsKey(id))items[id].Grant=keep.Value;
   Write();
  }
 }
}

sealed class Request {
 public Access Mode,Grant;
 public bool Automatic,Remember,Hosting;
 public string Peer,Name,Expected,Code;
 public int Revision;
 public bool Saved;
 public static bool Valid(Access a){return a==Access.Extend||a==Access.View||a==Access.Control;}
}

static class StartOption {
 const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
 const string Key="ConnectionDisplay";
 static string Command {get{return "\""+Application.ExecutablePath+"\" --tray";}}
 public static bool Enabled {
  get{using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Run))return k!=null&&String.Equals(k.GetValue(Key) as string,Command,StringComparison.OrdinalIgnoreCase);}
  set{using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Run)){
   if(value)k.SetValue(Key,Command);else k.DeleteValue(Key,false);
  }}
 }
}
