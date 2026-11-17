using System;using System.Linq;using InfiniteWorld.Generation;
class TestPrefabAccess
{
 static int checks;static void Check(bool condition,string message){checks++;if(!condition)throw new Exception(message);}
 static void Main(){int markerPrefabs=0,entrances=0;foreach(var group in VanillaPrefabCatalog.Entries.GroupBy(p=>p.Name)){var source=group.First(p=>p.Rotation==0);foreach(var target in group){for(int z=0;z<source.Depth;z+=3)for(int x=0;x<source.Width;x+=3){int xx=x,zz=z,w=source.Width,d=source.Depth;for(int r=0;r<target.Rotation;r++){int a=zz;zz=w-1-xx;xx=a;int b=w;w=d;d=b;}Check(source.Surface(x,z)==target.Surface(xx,zz)&&source.TerrainOffset(x,z)==target.TerrainOffset(xx,zz),"native catalog rotation mismatch "+target.Name);}
 var access=PrefabAccess.Entrances(target);if(access.Length>0)markerPrefabs++;foreach(var e in access){entrances++;Check(e.X>=0&&e.X<target.Width&&e.Z>=0&&e.Z<target.Depth,"entrance outside footprint");Check(e.X==0||e.X==target.Width-1||e.Z==0||e.Z==target.Depth-1,"entrance not on boundary");Check(e.HeightOffset==target.TerrainOffset(e.X,e.Z)+target.YOffset+1,"entrance native surface mismatch");Check(e.Access==PrefabAccessClass.VehicleDrivewayRequired||e.Access==PrefabAccessClass.FootpathRequired,"missing access requirement");}}
 }
 foreach(string name in new[]{"cabin_01","army_camp_01"})Check(VanillaPrefabCatalog.Entries.Where(p=>p.Name==name).All(p=>PrefabAccess.Entrances(p).Length>0&&!PrefabAccess.AllowsIsolated(p)),"verified road-dependent prefab treated as isolated");Check(markerPrefabs>0&&entrances>0,"empty access catalog");Console.WriteLine("PASS native-metadata access checks="+checks+" rotatedMarkerPrefabs="+markerPrefabs+" entrances="+entrances+" nativeDrivingConfirmed=false");}
}
