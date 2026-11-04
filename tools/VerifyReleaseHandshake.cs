using System;
using System.IO;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
using InfiniteWorld.Protocol;
class VerifyReleaseHandshake
{
 static int Main(string[] args){try{
  var profile=args.Length>2?CoherentProfile.Parse(File.ReadAllText(args[2])):new CoherentProfile(414141);string world=args.Length>3?IweWorldDefinition.Parse(File.ReadAllText(args[3])).Id:"release-codec-fixture";string generator=AdvancedWorldProfile.HandshakeIdentity(profile)+"~iwe:"+BuildIdentity.Id;
  var local=new CompatibilityIdentity("3.4.0 b10",CompatibilityIdentity.CurrentModVersion,CompatibilityIdentity.CurrentProtocolVersion,generator,world);
  if(args[0]=="write"){using(var writer=new BinaryWriter(File.Create(args[1])))HandshakeCodec.Write(writer,local,false);}
  else{bool reply;using(var reader=new BinaryReader(File.OpenRead(args[1]))){var peer=HandshakeCodec.Read(reader,out reply);local.RequireCompatible(peer);if(reply)throw new Exception("Unexpected response bit");}}
  Console.WriteLine("PASS release handshake codec build="+BuildIdentity.Id+" networkTested=false");return 0;
 }catch(Exception error){Console.Error.WriteLine(error);return 1;}}
}
