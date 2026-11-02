// Offline oracle uses the compiled authoritative generator, not a duplicate noise implementation.
using System;using System.IO;using InfiniteWorld.Core;using InfiniteWorld.Generation;
class VerifyBootstrapSource
{
 static int Main(string[] args){try{string dir=args[0];var d=IweWorldDefinition.Parse(File.ReadAllText(Path.Combine(dir,".iwe-world")));var p=CoherentProfile.Parse(File.ReadAllText(Path.Combine(dir,".iwe-coherent-profile")));if(p.Fingerprint!=d.ProfileFingerprint)throw new Exception("Profile mismatch");var source=new CoherentTerrainProvider(p);int count=0;using(var raw=new BinaryReader(File.OpenRead(Path.Combine(dir,"dtm.raw")))){if(raw.BaseStream.Length!=(long)d.Size*d.Size*2)throw new Exception("DTM extent");for(int z=0;z<d.Size;z+=37)for(int x=0;x<d.Size;x+=31){raw.BaseStream.Position=((long)z*d.Size+x)*2;var s=source.Sample(x-d.Size/2,z-d.Size/2);if(raw.ReadUInt16()!=(ushort)(s.Height*257f))throw new Exception("DTM differs from authoritative generator at "+x+","+z);Console.WriteLine(x+","+z+","+(int)s.Biome);count++;}}Console.Error.WriteLine("Verified own DTM samples="+count);return 0;}catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}}
}
