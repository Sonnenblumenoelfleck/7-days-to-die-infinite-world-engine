using System;using System.Linq;using System.Collections.Generic;using Mono.Cecil;
class AuditNativeWorld
{
 static IEnumerable<TypeDefinition> All(TypeDefinition t){yield return t;foreach(var n in t.NestedTypes.SelectMany(All))yield return n;}
 static void Main(string[] args){using(var a=AssemblyDefinition.ReadAssembly(args[0])){
 var anchors=new HashSet<string>{"GetWorldExtent","GetWorldSize","IsPositionInBounds","InBoundsForPlayersPercent","GetRadiationAt","IsPositionRadiated","heightMapWidth","heightMapHeight","worldSize","worldSizeHalf","DataWidth","DataHeight","MakeChunkKey","extractX","extractZ","AdjustBoundsForPlayers","ClampToValidWorldPos","ClampToValidWorldPosForMap","IsChunkInWorldBounds","GetWorldBounds"};
 var important=new HashSet<string>{"CanPlaceBlockAt","CanPlaceLandProtectionBlockAt","PlaceBlock","SetBlocksRPC","SetBlockRPC","SetBlock","DamageBlock","OnBlockActivated","GetRegionCoords","WorldBoundsUpdate","canEntityMove","GetFallingSavePosition","GenerateSingleChunk","BuildAroundPos","CreateAndConfigureTerrain","SpawnEntityInWorld","RemoveEntity","GetSpawnPoint","GetRandomSpawnPosition"};
 Console.WriteLine("token\tsignature\tparameters\treference\tIL_offset\tclassification");
 foreach(var t in a.MainModule.Types.SelectMany(All))foreach(var m in t.Methods.Where(x=>x.HasBody)){
 var parameters=string.Join(",",m.Parameters.Select(x=>x.ParameterType.FullName));bool emitted=false;
 foreach(var i in m.Body.Instructions){var member=i.Operand as MemberReference;if(member!=null&&(anchors.Contains(member.Name)||important.Contains(member.Name))){Console.WriteLine(m.MetadataToken.ToInt32()+"\t"+m.FullName+"\t"+parameters+"\t"+member.FullName+"\t"+i.Offset+"\t"+(anchors.Contains(member.Name)?"finite-or-coordinate-dependency":"interaction-dependency"));emitted=true;}}
 if(!emitted&&(important.Contains(m.Name)||((t.Name.StartsWith("NetPackage")||t.Name=="BlockChangeInfo"||t.Name=="Chunk")&&(m.Name=="read"||m.Name=="write"||m.Name=="Read"||m.Name=="Write"||m.Name=="ProcessPackage"))))Console.WriteLine(m.MetadataToken.ToInt32()+"\t"+m.FullName+"\t"+parameters+"\t(no direct selected anchor)\t0\tselected-entry");
 }
 }}
}
