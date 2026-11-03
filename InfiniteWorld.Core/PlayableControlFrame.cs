using System;
using System.IO;
namespace InfiniteWorld.Core
{
 public sealed class PlayableControlFrame
 {
  public readonly byte Kind;public readonly Guid Token;public readonly int Revision,Sequence,X,Z;public readonly bool Ready;
  public PlayableControlFrame(byte kind,Guid token,int revision,int sequence,int x,int z,bool ready)
  {if(kind<1||kind>3||token==Guid.Empty||revision<1||sequence<0||kind==1&&sequence!=0||kind!=1&&sequence==0||x< -32768||x>32767||z< -32768||z>32767)throw new InvalidDataException("Invalid playable control frame.");Kind=kind;Token=token;Revision=revision;Sequence=sequence;X=x;Z=z;Ready=ready;}
  public void Write(BinaryWriter writer){writer.Write((byte)1);writer.Write(Kind);writer.Write(Token.ToByteArray());writer.Write(Revision);writer.Write(Sequence);writer.Write(X);writer.Write(Z);writer.Write(Ready);}
  public static PlayableControlFrame Read(BinaryReader reader){if(reader.ReadByte()!=1)throw new InvalidDataException("Unknown playable protocol.");byte kind=reader.ReadByte();byte[] bytes=reader.ReadBytes(16);if(bytes.Length!=16)throw new EndOfStreamException();var token=new Guid(bytes);int revision=reader.ReadInt32(),sequence=reader.ReadInt32(),x=reader.ReadInt32(),z=reader.ReadInt32();byte ready=reader.ReadByte();if(ready>1)throw new InvalidDataException("Invalid readiness flag.");return new PlayableControlFrame(kind,token,revision,sequence,x,z,ready==1);}
 }
}
