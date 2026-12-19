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
 public static bool ValidName(string s){return s!=null&&s.Length>0&&s.Length<=63&&s.All(c=>char.IsLetterOrDigit(c)||c=='-'||c=='_');}
 static string Fingerprint(ECDsaCng id){return Hex(Hash(id.Key.Export(CngKeyBlobFormat.EccPublicBlob)));}
 public static string LocalId(){using(var id=Identity(Root))return Fingerprint(id);}
 public static Link Open(Stream stream,Request req,Devices store,Action<string> show,Func<Request,Access> approve){
  using(var id=Identity(Root))return Connect(stream,req,store,show,approve,id);
 }
 internal static Link Connect(Stream stream,Request req,Devices store,Action<string> show,Func<Request,Access> approve,ECDsaCng id){
  bool host=req.Hosting;
  req.Revision=store.Revision;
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
    string name=Encoding.UTF8.GetString(link.Receive(384));
    if(!ValidName(name))throw new IOException("Unexpected device name.");
    req.Name=name;req.Peer=Hex(Hash(peer));req.Code=code;
    if(!host&&req.Peer!=req.Expected)throw new IOException("The device identity changed. Pair again.");
    Device saved=store.Get(req.Peer);
    if(host){
     var msg=link.Receive(128);
     if(msg.Length!=4||msg[0]!=20||!Request.Valid((Access)msg[1])||msg[2]>1||msg[3]>1)
      throw new IOException("Update both computers to Connection 2.0.");
     req.Mode=(Access)msg[1];req.Automatic=msg[2]==1;req.Remember=msg[3]==1;
     bool known=saved!=null&&saved.Allows(req.Mode,req.Automatic);
     if(req.Automatic&&(!known||!req.Remember||req.Mode!=Access.Extend)){
      link.Send(new byte[]{0});throw new IOException("Automatic connection unavailable.");
     }
     req.Grant=known?saved.Grant:approve(req);
     if((req.Grant&req.Mode)!=req.Mode||store.Revision!=req.Revision){
      link.Send(new byte[]{0});throw new IOException("Request declined.");
     }
     req.Saved=req.Remember;
     link.Send(new byte[]{20,(byte)req.Mode,(byte)(req.Saved?1:0)});
     if(!link.Receive(128).SequenceEqual(new byte[]{20,1}))throw new IOException("Receiver disconnected.");
    }else{
     if(!Request.Valid(req.Mode)||req.Automatic&&(req.Mode!=Access.Extend||saved==null||!saved.Auto||saved.Paused))
      throw new IOException("Automatic connection paused.");
     if(!req.Automatic)show(code);
     link.Send(new byte[]{20,(byte)req.Mode,(byte)(req.Automatic?1:0),(byte)(req.Remember?1:0)});
     var reply=link.Receive(128);
     if(reply.Length!=3||reply[0]!=20||reply[1]!=(byte)req.Mode||reply[2]>1||store.Revision!=req.Revision)
      throw new IOException("The other PC declined or paused. Connect manually to pair again.");
     req.Saved=req.Remember&&reply[2]==1;
     if(req.Automatic&&!req.Saved)throw new IOException("Permission changed.");
     link.Send(new byte[]{20,1});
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
  TwoChecks.Pairing();
 }
}
