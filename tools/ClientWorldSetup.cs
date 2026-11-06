using System;
using System.IO;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
class ClientWorldSetup
{
 static int Main(string[] args){try{
  if(args.Length!=2)throw new ArgumentException("ROOT OUTPUT_WORLD");
  if(File.ReadAllText(Path.Combine(args[0],".iwe-infinite"))!=IweInfiniteWorld.Configuration)throw new InvalidDataException("Unsupported infinite world mapping");
  var definition=IweWorldDefinition.FromRoot(args[0]);
  var profile=CoherentProfile.Parse(File.ReadAllText(Path.Combine(args[0],".iwe-coherent-profile")));
  int density=AdvancedWorldProfile.CityDensity(File.ReadAllText(Path.Combine(args[0],".iwe-advanced-profile")));
  var settings=RegionalWorldSettings.FromProfile(File.ReadAllText(Path.Combine(args[0],".iwe-advanced-profile")));
  bool features=AdvancedWorldProfile.HasFeatures(File.ReadAllText(Path.Combine(args[0],".iwe-advanced-profile")));
  if(File.ReadAllText(Path.Combine(args[0],".iwe-advanced-profile"))!=AdvancedWorldProfile.Canonical(profile,features,density,settings))throw new InvalidDataException("World profile implementation differs from this release");
  IweWorldBootstrapper.Create(args[1],definition,profile,p=>Console.WriteLine("IWE client bootstrap "+p+"%"),true,features,density,settings);
  return 0;
 }catch(Exception error){Console.Error.WriteLine(error.Message);return 1;}}
}
