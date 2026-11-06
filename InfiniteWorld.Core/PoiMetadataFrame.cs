using System;using System.IO;using System.Text;
namespace InfiniteWorld.Core
{
 // One bounded public-world descriptor, no server paths, accounts or authority controls.
 public sealed class PoiMetadataFrame
 {
  public string Id,Prefab,Tags,QuestTags;public long X,Z;public int Y,Width,Height,Depth;public byte Tier,Rotation;
  public void Validate(){if(string.IsNullOrEmpty(Id)||Id.Length>256||string.IsNullOrEmpty(Prefab)||Prefab.Length>128||(Tags??"").Length>2048||(QuestTags??"").Length>2048||Width<1||Width>512||Depth<1||Depth>512||Height<1||Height>256||Y<0||Y+Height>256||Tier>10||Rotation>3)throw new InvalidDataException("Invalid public POI metadata");}
  private static void String(BinaryWriter w,string s,int max){var b=Encoding.UTF8.GetBytes(s??"");if(b.Length>max)throw new InvalidDataException("POI string budget exceeded");w.Write((ushort)b.Length);w.Write(b);}
  private static string String(BinaryReader r,int max){int n=r.ReadUInt16();if(n>max)throw new InvalidDataException("POI string budget exceeded");var b=r.ReadBytes(n);if(b.Length!=n)throw new EndOfStreamException();return new UTF8Encoding(false,true).GetString(b);}
  public void Write(BinaryWriter w){Validate();w.Write((byte)1);String(w,Id,256);String(w,Prefab,128);String(w,Tags,2048);String(w,QuestTags,2048);w.Write(X);w.Write(Z);w.Write(Y);w.Write(Width);w.Write(Height);w.Write(Depth);w.Write(Tier);w.Write(Rotation);}
  public static PoiMetadataFrame Read(BinaryReader r){if(r.ReadByte()!=1)throw new InvalidDataException("Unknown POI metadata protocol");var p=new PoiMetadataFrame{Id=String(r,256),Prefab=String(r,128),Tags=String(r,2048),QuestTags=String(r,2048),X=r.ReadInt64(),Z=r.ReadInt64(),Y=r.ReadInt32(),Width=r.ReadInt32(),Height=r.ReadInt32(),Depth=r.ReadInt32(),Tier=r.ReadByte(),Rotation=r.ReadByte()};p.Validate();return p;}
 }
}
