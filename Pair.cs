using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Net;
using System.Net.Sockets;
using System.Threading;

static class Pair {
 static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Connection","v3");
 static string Trusted {get{return Path.Combine(Root,"receivers");}}
 public static void Forget(){if(File.Exists(Trusted))File.Delete(Trusted);}
 static byte[] Hash(byte[] data){using(var h=SHA256.Create())return h.ComputeHash(data);}
 static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","");}
 static byte[] Read(BinaryReader r,int n){var b=r.ReadBytes(n);if(b.Length!=n)throw new EndOfStreamException();return b;}
 static byte[] Exchange(BinaryReader r,BinaryWriter w,byte[] b){w.Write(b);return Read(r,b.Length);}
 static ECDsaCng Identity(string folder){
  Directory.CreateDirectory(folder);string file=Path.Combine(folder,"identity");
  if(!File.Exists(file)){
   using(var temp=new ECDsaCng(256)){
    var bytes=ProtectedData.Protect(temp.Key.Export(CngKeyBlobFormat.EccPrivateBlob),null,DataProtectionScope.CurrentUser);
    using(var f=File.Open(file,FileMode.CreateNew,FileAccess.Write))f.Write(bytes,0,bytes.Length);
   }
  }
  var raw=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
  try{using(var k=CngKey.Import(raw,CngKeyBlobFormat.EccPrivateBlob))return new ECDsaCng(k);}
  finally{Array.Clear(raw,0,raw.Length);}
 }
 public static Link Open(Stream stream,bool host,string expected,Action<string> show,Func<string,string,bool> approve,bool remember){
  using(var id=Identity(Root)){
   return Connect(stream,host,expected,show,approve,id,
    fp=>File.Exists(Trusted)&&File.ReadAllLines(Trusted).Contains(fp),
    fp=>{if(remember)File.AppendAllText(Trusted,fp+Environment.NewLine);});
  }
 }
 static Link Connect(Stream stream,bool host,string expected,Action<string> show,Func<string,string,bool> approve,ECDsaCng id,Func<string,bool> known,Action<string> save){
  var r=new BinaryReader(stream);var w=new BinaryWriter(stream);
  using(var dh=new ECDiffieHellmanCng(256)){
   dh.KeyDerivationFunction=ECDiffieHellmanKeyDerivationFunction.Hash;dh.HashAlgorithm=CngAlgorithm.Sha256;
   byte[] mine=dh.PublicKey.ToByteArray().Concat(id.Key.Export(CngKeyBlobFormat.EccPublicBlob)).Concat(Link.Random(32)).ToArray();
   var commitment=Exchange(r,w,Hash(mine));var other=Exchange(r,w,mine);
   if(!Hash(other).SequenceEqual(commitment))throw new IOException("Invalid pairing request.");
   var transcript=Hash(host?mine.Concat(other).ToArray():other.Concat(mine).ToArray());
   byte[] peer=other.Skip(72).Take(72).ToArray();
   var proof=Exchange(r,w,id.SignData(transcript));
   using(var k=CngKey.Import(peer,CngKeyBlobFormat.EccPublicBlob))
   using(var verifier=new ECDsaCng(k)){
    if(!verifier.VerifyData(transcript,proof))throw new IOException("Device identity check failed.");
   }
   byte[] shared;
   using(var pub=ECDiffieHellmanCngPublicKey.FromByteArray(other.Take(72).ToArray(),CngKeyBlobFormat.EccPublicBlob))shared=dh.DeriveKeyMaterial(pub);
   using(var h=new HMACSHA256(shared)){
    var link=new Link(stream,h.ComputeHash(transcript),host);
    var code=(BitConverter.ToUInt32(h.ComputeHash(transcript.Concat(new byte[]{1}).ToArray()),0)%1000000).ToString("D6");
    link.Send(Encoding.UTF8.GetBytes(Environment.MachineName));
    string name=Encoding.UTF8.GetString(link.Receive());
    if(name.Length<1||name.Length>63||!name.All(c=>char.IsLetterOrDigit(c)||c=='-'||c=='_')||(!host&&expected!=name))throw new IOException("Unexpected device name.");
    if(host){
     string fp=Hex(Hash(peer));bool trusted=known(fp);
     bool yes=trusted||approve(name,code);
     link.Send(new byte[]{(byte)(yes?1:0)});
     if(!yes)throw new IOException("Request declined.");
     if(!link.Receive().SequenceEqual(new byte[]{1}))throw new IOException("Receiver disconnected.");
     if(!trusted)save(fp);
    }else{
     show(code);
     if(!link.Receive().SequenceEqual(new byte[]{1}))throw new IOException("Host declined the connection.");
     link.Send(new byte[]{1});
    }
    return link;
   }
  }
 }
 public static void Test(){
  string folder=Path.Combine(Path.GetTempPath(),"Connection-"+Guid.NewGuid().ToString("N"));
  try{
   using(var original=Identity(folder))using(var restored=Identity(folder)){
    if(!restored.VerifyData(new byte[]{1},original.SignData(new byte[]{1})))throw new Exception("Device identity changed.");
   }
   Console.WriteLine("Protected identity reload passed.");
  }finally{File.Delete(Path.Combine(folder,"identity"));if(Directory.Exists(folder))Directory.Delete(folder);}
  using(var host=new ECDsaCng(256))using(var device=new ECDsaCng(256))using(var second=new ECDsaCng(256)){
   string stored=null;
   for(int pass=0;pass<4;pass++){
    bool deny=pass==2;string shown=null,actual=null;Exception failure=null;
    var l=new TcpListener(IPAddress.Loopback,0);l.Start();
    var t=new Thread(delegate(){
     try{using(var c=new TcpClient()){c.Connect((IPEndPoint)l.LocalEndpoint);c.ReceiveTimeout=5000;
      var link=Connect(c.GetStream(),false,Environment.MachineName,s=>shown=s,null,deny?second:device,null,null);
      link.Send(new byte[]{42});
     }}catch(Exception e){failure=e;}
    });t.Start();
    using(var c=l.AcceptTcpClient()){
     l.Stop();c.ReceiveTimeout=5000;
     try{var link=Connect(c.GetStream(),true,null,null,(n,s)=>{actual=s;return !deny;},host,x=>x==stored,x=>stored=x);
      if(deny||link.Receive()[0]!=42)throw new Exception("Unexpected result");
     }catch(IOException e){if(!deny||e.Message!="Request declined.")throw;}
    }
    t.Join();if((pass==1)!=(actual==null)||actual!=null&&actual!=shown||deny!=(failure!=null))throw new Exception("Pair check failed "+pass+" "+failure);
    if(pass==2)stored=null;
   }
   Console.WriteLine("Approval, matching codes, trusted reconnect, impostor rejection and forgetting passed.");
  }
 }
}

