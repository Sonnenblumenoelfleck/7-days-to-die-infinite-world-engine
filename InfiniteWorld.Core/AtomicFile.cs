using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace InfiniteWorld.Core
{
 /// <summary>Whole-file replacement: a reader sees the previous or the new content, never a part. The temporary file is removed on every failure.</summary>
 public static class AtomicFile
 {
  private static readonly Regex temporary=new Regex(@"\.tmp-[0-9a-f]{32}$",RegexOptions.CultureInvariant);
  public static void Write(string path,Action<Stream> content){Write(path,content,true);}
  /// <summary>For caches with a checksum of their own: whole files as well, but without waiting for the disk. After a power failure the file may be damaged.</summary>
  public static void WriteCache(string path,byte[] bytes,int count){Write(path,s=>s.Write(bytes,0,count),false);}
  private static void Write(string path,Action<Stream> content,bool durable)
  {
   if(content==null)throw new ArgumentNullException("content");string temp=path+".tmp-"+Guid.NewGuid().ToString("N");bool moved=false;
   try
   {
    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,durable?4096:1)){content(stream);if(durable)stream.Flush(true);}
    if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);moved=true;
   }
   finally{if(!moved)Discard(temp);}
  }
  public static void Write(string path,byte[] bytes){if(bytes==null)throw new ArgumentNullException("bytes");Write(path,s=>s.Write(bytes,0,bytes.Length));}
  public static void WriteText(string path,string text){Write(path,new UTF8Encoding(false).GetBytes(text));}
  /// <summary>Removes leftovers of interrupted writes. Only names made by this class and older than the given age.</summary>
  public static int RemoveLeftovers(string directory,TimeSpan age)
  {
   int n=0;if(!Directory.Exists(directory))return 0;foreach(string file in Directory.GetFiles(directory,"*.tmp-*"))if(temporary.IsMatch(file)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(file)>age&&Discard(file))n++;return n;
  }
  public static bool Discard(string file){try{File.Delete(file);return true;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
  public static byte[] Hash(byte[] bytes,int offset,int count){using(var sha=SHA256.Create())return sha.ComputeHash(bytes,offset,count);}
  public static bool Same(byte[] hash,byte[] bytes,int offset){if(offset<0||offset+hash.Length>bytes.Length)return false;int d=0;for(int i=0;i<hash.Length;i++)d|=hash[i]^bytes[offset+i];return d==0;}
 }
}
