using System;
namespace InfiniteWorld.Core
{
 // GameStartDone announces client startup, not completion of the asynchronous native world load.
 public static class ClientWorldBinding
 {
  public static bool MayAttach(object owner,object candidate,bool cacheReady,bool terrainBound,bool handshakeValidated,string peerWorld,string expectedWorld)
  {
   return owner==null&&candidate!=null&&cacheReady&&terrainBound&&handshakeValidated&&!string.IsNullOrEmpty(expectedWorld)&&string.Equals(peerWorld,expectedWorld,StringComparison.Ordinal);
  }
 }
}
