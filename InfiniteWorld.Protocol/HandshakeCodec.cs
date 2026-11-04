using System;
using System.IO;
using System.Text;
using InfiniteWorld.Core;

namespace InfiniteWorld.Protocol
{
    /// <summary>Bounded payload codec. Native 7DTD package framing remains outside this codec.</summary>
    public static class HandshakeCodec
    {
        public static CompatibilityIdentity Read(BinaryReader reader, out bool response)
        {
            response=reader.ReadBoolean();int protocol=reader.ReadInt32();
            return new CompatibilityIdentity(ReadText(reader),ReadText(reader),protocol,ReadText(reader),ReadText(reader));
        }
        public static void Write(BinaryWriter writer,CompatibilityIdentity identity,bool response)
        {
            if(identity==null)throw new ArgumentNullException("identity");
            writer.Write(response);writer.Write(identity.ProtocolVersion);
            WriteText(writer,identity.GameVersion);WriteText(writer,identity.ModVersion);WriteText(writer,identity.GeneratorVersion);WriteText(writer,identity.WorldId);
        }
        private static string ReadText(BinaryReader reader)
        {
            int length=reader.ReadByte();if(length==0 || length>128)throw new InvalidDataException("Invalid IWE identity length.");
            byte[] bytes=reader.ReadBytes(length);if(bytes.Length!=length)throw new EndOfStreamException();
            return new UTF8Encoding(false,true).GetString(bytes);
        }
        private static void WriteText(BinaryWriter writer,string value)
        {
            byte[] bytes=new UTF8Encoding(false,true).GetBytes(value ?? "");
            if(bytes.Length==0 || bytes.Length>128)throw new InvalidDataException("Invalid IWE identity length.");
            writer.Write((byte)bytes.Length);writer.Write(bytes);
        }
    }
}
