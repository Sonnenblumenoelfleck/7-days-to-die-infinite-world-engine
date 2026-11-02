// Independent cross-check using installed Mono.Cecil. Does not execute game code.
using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
class VerifyGameMetadata
{
    static int Main(string[] args)
    {
        int expectedBuild=args.Length>1?int.Parse(args[1]):9;
        Require(expectedBuild==9||expectedBuild==10,"Explicit supported inspection build");
        using (var assembly = AssemblyDefinition.ReadAssembly(args[0]))
        {
            var constants = assembly.MainModule.GetType("Constants");
            Require((int)constants.Fields.Single(f=>f.Name=="cVersionMajor").Constant==3,"Major");
            Require((int)constants.Fields.Single(f=>f.Name=="cVersionMinor").Constant==40,"Minor");
            Require((int)constants.Fields.Single(f=>f.Name=="cVersionBuild").Constant==expectedBuild,"Build");
            string[] signatures = {
                "System.Void IModApi::InitMod(Mod)",
                "System.Void Origin::Reposition(UnityEngine.Vector3)",
                "System.Void Origin::DoReposition(UnityEngine.Vector3)",
                "System.Void ChunkManager::DetermineChunksToLoad()",
                "ChunkManager/ChunkObserver ChunkManager::AddChunkObserver(UnityEngine.Vector3,System.Boolean,System.Int32,System.Int32)",
                "System.Void ChunkManager::SendChunksToClients()",
                "System.Void ChunkCluster::UnloadChunk(Chunk)",
                "System.Boolean ChunkProviderGenerateWorldFromRaw::GetWorldExtent(Vector3i&,Vector3i&)",
                "Vector2i ChunkProviderGenerateWorldFromRaw::GetWorldSize()",
                "Chunk RegionFileManager::GetChunkSync(System.Int64)",
                "System.Void RegionFile::WriteData(System.Int32,System.Int32,System.Int32,System.Byte,System.Byte[],System.Boolean)",
                "System.Void NetPackagePlayerLogin::ProcessPackage(World,GameManager)",
                "System.Collections.IEnumerator WorldGenerationEngineFinal.WorldBuilder::GenerateData()"
            };
            var methods=assembly.MainModule.Types.SelectMany(t=>t.Methods).ToDictionary(m=>m.FullName);
            foreach(var signature in signatures){if(!methods.ContainsKey(signature))foreach(var m in methods.Values.Where(m=>signature.Contains("::"+m.Name+"(")))Console.WriteLine("ACTUAL "+m.FullName);Require(methods.ContainsKey(signature),signature);Console.WriteLine(methods[signature].MetadataToken+" "+signature);}
            var versionNew=constants.Methods.Single(m=>m.Name==".cctor").Body.Instructions.First(i=>i.OpCode==OpCodes.Newobj);
            Require(((MethodReference)versionNew.Operand).DeclaringType.FullName=="VersionInformation","Version constructor");
            var cursor=versionNew.Previous;
            Require(cursor.OpCode==OpCodes.Ldc_I4_S && (sbyte)cursor.Operand==expectedBuild,"Initializer build");cursor=cursor.Previous;
            Require(cursor.OpCode==OpCodes.Ldc_I4_S && (sbyte)cursor.Operand==40,"Initializer minor");cursor=cursor.Previous;
            Require(cursor.OpCode==OpCodes.Ldc_I4_3,"Initializer major");cursor=cursor.Previous;
            Require(cursor.OpCode==OpCodes.Ldc_I4_1,"Initializer release");
            var world=assembly.MainModule.GetType("WorldConstants");
            foreach(var pair in new[]{Tuple.Create("ChunkBlockXDim",16),Tuple.Create("ChunkBlockYDim",256),Tuple.Create("ChunkBlockZDim",16)})
                Require((int)world.Fields.Single(f=>f.Name==pair.Item1).Constant==pair.Item2,pair.Item1);
            Console.WriteLine("PASS independent Cecil metadata cross-check: V3.4.0 b"+expectedBuild+" constants, initializer, 13 signatures, chunk dimensions");
            return 0;
        }
    }
    static void Require(bool value,string context){if(!value)throw new Exception("Unexpected game metadata: "+context);}
}
