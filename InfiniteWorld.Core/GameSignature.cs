using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Reflection;using System.Reflection.Emit;using System.Security.Cryptography;using System.Text;using System.Text.RegularExpressions;
namespace InfiniteWorld.Core
{
 /// <summary>Names of game members that do not depend on metadata tokens. Same notation as the reviewed manifests.</summary>
 public static class GameSignature
 {
  public static string Of(Type t)
  {
   if(t.IsByRef)return Of(t.GetElementType())+"&";
   if(t.IsPointer)return Of(t.GetElementType())+"*";
   if(t.IsArray){int rank=t.GetArrayRank();return Of(t.GetElementType())+(rank==1?"[]":"["+string.Join(",",Enumerable.Repeat("0...",rank))+"]");}
   if(t.IsGenericParameter)return t.Name;
   string name=Name(t);return t.IsGenericType&&!t.IsGenericTypeDefinition?name+"<"+string.Join(",",t.GetGenericArguments().Select(Of))+">":name;
  }
  /// <summary>Name without generic arguments; nested types are separated by a slash.</summary>
  public static string Name(Type t){if(t.IsGenericType&&!t.IsGenericTypeDefinition)t=t.GetGenericTypeDefinition();return (t.FullName??t.Name).Replace('+','/');}
  public static string Of(MethodBase m)
  {
   var info=m as MethodInfo;string generic=m.IsGenericMethod&&!m.IsGenericMethodDefinition?"<"+string.Join(",",m.GetGenericArguments().Select(Of))+">":"";
   return Of(info==null?typeof(void):info.ReturnType)+" "+Of(m.DeclaringType)+"::"+m.Name+generic+"("+string.Join(",",m.GetParameters().Select(p=>Of(p.ParameterType)))+")";
  }
  public static string Of(FieldInfo f){return Of(f.FieldType)+" "+Of(f.DeclaringType)+"::"+f.Name;}
  public static string Of(MemberInfo m){var t=m as Type;if(t!=null)return Of(t);var f=m as FieldInfo;return f!=null?Of(f):Of((MethodBase)m);}
  internal const BindingFlags Declared=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
  internal static IEnumerable<MethodBase> Methods(Type t){return t.GetMethods(Declared).Cast<MethodBase>().Concat(t.GetConstructors(Declared));}
 }
 public struct IlInstruction{public int Offset;public OpCode Code;public object Operand;}
 /// <summary>Reads method bodies through reflection, so the running game and the offline tool use the same code.</summary>
 public static class IlReader
 {
  private static readonly OpCode[] one=new OpCode[256],two=new OpCode[256];private static readonly bool[] knownOne=new bool[256],knownTwo=new bool[256];
  static IlReader(){foreach(var field in typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static)){var code=(OpCode)field.GetValue(null);int value=(ushort)code.Value;if(value<256){one[value]=code;knownOne[value]=true;}else if(value>>8==0xfe){two[value&255]=code;knownTwo[value&255]=true;}}}
  /// <summary>Tokens stay integers; branch targets are absolute offsets.</summary>
  public static List<IlInstruction> Read(byte[] il)
  {
   var result=new List<IlInstruction>();int at=0;
   while(at<il.Length)
   {
    int start=at,value=il[at++];OpCode code;
    if(value==0xfe){value=il[at++];if(!knownTwo[value])throw new FormatException("Unknown instruction fe"+value.ToString("x2"));code=two[value];}else{if(!knownOne[value])throw new FormatException("Unknown instruction "+value.ToString("x2"));code=one[value];}
    object operand=null;
    switch(code.OperandType)
    {
     case OperandType.InlineNone:break;
     case OperandType.ShortInlineBrTarget:operand=at+1+(sbyte)il[at];at+=1;break;
     case OperandType.InlineBrTarget:operand=at+4+BitConverter.ToInt32(il,at);at+=4;break;
     case OperandType.ShortInlineI:operand=code==OpCodes.Ldc_I4_S?(object)(int)(sbyte)il[at]:(int)il[at];at+=1;break;
     case OperandType.ShortInlineVar:operand=(int)il[at];at+=1;break;
     case OperandType.InlineVar:operand=(int)BitConverter.ToUInt16(il,at);at+=2;break;
     case OperandType.InlineI8:operand=BitConverter.ToInt64(il,at);at+=8;break;
     case OperandType.InlineR:operand=BitConverter.DoubleToInt64Bits(BitConverter.ToDouble(il,at));at+=8;break;
     case OperandType.ShortInlineR:operand=BitConverter.ToInt32(il,at);at+=4;break;
     case OperandType.InlineSwitch:int n=BitConverter.ToInt32(il,at);at+=4;var targets=new int[n];int end=at+n*4;for(int i=0;i<n;i++,at+=4)targets[i]=end+BitConverter.ToInt32(il,at);operand=targets;break;
     default:operand=BitConverter.ToInt32(il,at);at+=4;break;
    }
    result.Add(new IlInstruction{Offset=start,Code=code,Operand=operand});
   }
   return result;
  }
  public static bool IsMember(OpCode code){var t=code.OperandType;return t==OperandType.InlineMethod||t==OperandType.InlineField||t==OperandType.InlineType||t==OperandType.InlineTok;}
  public static MemberInfo Resolve(MethodBase owner,int token){return owner.Module.ResolveMember(token,owner.DeclaringType!=null&&owner.DeclaringType.IsGenericType?owner.DeclaringType.GetGenericArguments():null,owner.IsGenericMethod?owner.GetGenericArguments():null);}
 }
 /// <summary>Reads one method reference from the metadata of its file, for references that reflection cannot resolve.</summary>
 public static class MemberReference
 {
  /// <summary>The method of the named class with this name, kind and number of parameters. Null unless there is exactly one: nothing is guessed. Its own signature goes into the print, so another one is still a difference.</summary>
  public static MethodBase Find(MethodBase user,int token)
  {
   if(token>>24!=10)return null;string name;int parent,count,generic;bool instance;if(!Read(File.ReadAllBytes(user.Module.FullyQualifiedName),token&0xffffff,out parent,out name,out count,out instance,out generic))return null;
   var type=user.Module.ResolveType(parent,user.DeclaringType!=null&&user.DeclaringType.IsGenericType?user.DeclaringType.GetGenericArguments():null,user.IsGenericMethod?user.GetGenericArguments():null);
   var same=GameSignature.Methods(type).Where(m=>m.Name==name&&m.GetParameters().Length==count&&m.IsStatic!=instance&&(m.IsGenericMethodDefinition?m.GetGenericArguments().Length:0)==generic).Take(2).ToArray();return same.Length==1?same[0]:null;
  }
  /// <summary>Row of the MemberRef table (ECMA-335, II.22.25).</summary>
  public static bool Read(byte[] file,int row,out int parent,out string name,out int parameters,out bool instance,out int generic)
  {
   parent=0;name=null;parameters=0;instance=false;generic=0;var m=new MetadataTables(file);if(row<1||row>m.Rows(10))return false;
   int data=m.Row(10,row),owner=m.Coded(3,2,1,26,6,27),from=m.Read(data,owner);var kinds=new[]{2,1,26,6,27};if((from&7)>4||kinds[from&7]==26||kinds[from&7]==6)return false;parent=kinds[from&7]<<24|from>>3;
   name=m.Text(m.Read(data+owner,m.TextSize));int next=m.Blobs+m.Read(data+owner+m.TextSize,m.BlobSize);Func<int> number=()=>{int b=file[next++];if(b<128)return b;if(b<192)return (b&63)<<8|file[next++];int v=(b&31)<<24|file[next]<<16|file[next+1]<<8|file[next+2];next+=3;return v;};
   number();int kind=file[next++];if((kind&15)==6)return false;instance=(kind&32)!=0;if((kind&16)!=0)generic=number();parameters=number();return true;
  }
 }
 /// <summary>Rows of the metadata tables of one assembly file (ECMA-335, II.22 and II.24), up to the explicit implementations.</summary>
 public sealed class MetadataTables
 {
  private readonly byte[] file;private readonly int[] rows=new int[64],start=new int[27],size;private readonly int strings,guids;public readonly int Blobs,TextSize,BlobSize;public readonly Guid Module;
  public MetadataTables(byte[] file)
  {
   this.file=file;int pe=I4(0x3c),sections=U2(pe+6),optional=pe+24,table=optional+U2(pe+20);Func<int,int> at=rva=>{for(int i=0;i<sections;i++){int s=table+i*40,from=I4(s+12);if(rva>=from&&rva<from+Math.Max(I4(s+8),I4(s+16)))return rva-from+I4(s+20);}throw new FormatException("Address outside the file");};
   int root=at(I4(at(I4(optional+(U2(optional)==0x20b?112:96)+14*8))+8));if(I4(root)!=0x424a5342)throw new FormatException("No metadata");int stream=root+16+I4(root+12),streams=U2(stream+2),tables=0;stream+=4;
   for(int i=0;i<streams;i++){int end=stream+8;while(file[end]!=0)end++;string title=Encoding.ASCII.GetString(file,stream+8,end-stream-8);int from=root+I4(stream);if(title=="#~")tables=from;else if(title=="#Strings")strings=from;else if(title=="#Blob")Blobs=from;else if(title=="#GUID")guids=from;stream=stream+8+((end-stream-8+4)&~3);}
   if(tables==0||strings==0||Blobs==0||guids==0)throw new FormatException("Unknown metadata layout");int heaps=file[tables+6];long valid=BitConverter.ToInt64(file,tables+8);int data=tables+24;for(int i=0;i<64;i++)if((valid>>i&1)!=0){rows[i]=I4(data);data+=4;}if((heaps&0x40)!=0)data+=4;
   int text=TextSize=(heaps&1)!=0?4:2,guid=(heaps&2)!=0?4:2,blob=BlobSize=(heaps&4)!=0?4:2,typed=Coded(2,2,1,27);
   size=new[]{2+text+3*guid,Coded(2,0,26,35,1)+2*text,4+2*text+typed+Index(4)+Index(6),Index(4),2+text+blob,Index(6),8+text+blob+Index(8),Index(8),4+text,Index(2)+typed,Coded(3,2,1,26,6,27)+text+blob,
    2+Coded(2,4,8,23)+blob,Coded(5,6,4,1,2,8,9,10,0,14,23,20,17,26,27,32,35,38,39,40,42,44,43)+Coded(3,6,10)+blob,Coded(1,4,8)+blob,2+Coded(2,2,6,32)+blob,6+Index(2),4+Index(4),blob,Index(2)+Index(20),Index(20),2+text+typed,Index(2)+Index(23),Index(23),2+text+blob,2+Index(6)+Coded(1,20,23),Index(2)+2*Coded(1,6,10)};
   for(int i=0;i<size.Length;i++){start[i]=data;data+=rows[i]*size[i];}if(data>file.Length)throw new FormatException("Metadata outside the file");
   int id=Read(start[0]+2+text,guid);var bytes=new byte[16];Array.Copy(file,guids+(id-1)*16,bytes,0,16);Module=new Guid(bytes);
  }
  private int U2(int p){return BitConverter.ToUInt16(file,p);}private int I4(int p){return BitConverter.ToInt32(file,p);}
  public int Rows(int table){return rows[table];}
  /// <summary>Position of a row in the file; rows are counted from 1.</summary>
  public int Row(int table,int row){if(row<1||row>rows[table])throw new FormatException("Row outside the table");return start[table]+(row-1)*size[table];}
  public int Read(int at,int bytes){return bytes==4?I4(at):U2(at);}
  /// <summary>Bytes of a reference to one table, and of one to any of several tables.</summary>
  public int Index(int table){return rows[table]>65535?4:2;}public int Coded(int bits,params int[] of){return of.Max(t=>rows[t])>=1<<16-bits?4:2;}
  public string Text(int at){int from=strings+at,end=from;while(file[end]!=0)end++;return Encoding.UTF8.GetString(file,from,end-from);}
 }
 /// <summary>What a method does, independent of tokens, offsets and compiler generated numbering: instructions with named operands,
 /// control flow, locals and exception regions. Lambdas and iterators belong to the method that contains them.
 /// Equal prints mean equal code in this method; nothing is said about the methods it calls.</summary>
 public static class IlFingerprint
 {
  private static readonly Regex numbering=new Regex(@"(?<=__)\d+(_\d+)?|(?<=<>c__DisplayClass)\d+(_\d+)?|(?<=CS\$<>8__locals)\d+",RegexOptions.CultureInvariant);
  private static string Stable(string name){return name.IndexOf('<')<0?name:numbering.Replace(name,"#");}
  private static bool Generated(MemberInfo m){return m!=null&&m.Name.Length>0&&m.Name[0]=='<';}
  /// <summary>Null without a managed body. Throws when the body refers to something that cannot be resolved.</summary>
  public static string Of(MethodBase method,ICollection<MethodBase> callees=null)
  {
   if(method.GetMethodBody()==null)return null;var text=new StringBuilder();Append(method,text,new HashSet<string>(StringComparer.Ordinal),callees,0);
   using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
  }
  // The offline tool runs in another Mono than the game. There a base library method may differ in a marker only (ReadOnlySpan indexer), and its reference is not resolved.
  private static MemberInfo Named(MethodBase method,int token)
  {
   try{return IlReader.Resolve(method,token);}
   catch(MissingMethodException){var found=MemberReference.Find(method,token);if(found==null)throw;return found;}
  }
  private static void Append(MethodBase method,StringBuilder text,HashSet<string> seen,ICollection<MethodBase> callees,int depth)
  {
   var body=method.GetMethodBody();if(body==null||!seen.Add(GameSignature.Of(method)))return;var code=IlReader.Read(body.GetILAsByteArray());var index=new Dictionary<int,int>();for(int i=0;i<code.Count;i++)index[code[i].Offset]=i;index[body.GetILAsByteArray().Length]=code.Count;
   text.Append("method ").Append(method.IsStatic?"static":"instance").Append(body.InitLocals?" init":"").Append('\n');foreach(var local in body.LocalVariables)text.Append("local ").Append(Stable(GameSignature.Of(local.LocalType))).Append(local.IsPinned?" pinned":"").Append('\n');
   foreach(var region in body.ExceptionHandlingClauses)text.Append("region ").Append(region.Flags).Append(' ').Append(index[region.TryOffset]).Append(' ').Append(index[region.TryOffset+region.TryLength]).Append(' ').Append(index[region.HandlerOffset]).Append(' ').Append(index[region.HandlerOffset+region.HandlerLength]).Append(' ').Append(region.Flags==ExceptionHandlingClauseOptions.Clause?GameSignature.Of(region.CatchType):region.Flags==ExceptionHandlingClauseOptions.Filter?index[region.FilterOffset].ToString(CultureInfo.InvariantCulture):"").Append('\n');
   var nested=new List<MethodBase>();
   foreach(var item in code)
   {
    string name=item.Code.Name;bool branch=item.Code.OperandType==OperandType.ShortInlineBrTarget||item.Code.OperandType==OperandType.InlineBrTarget;if(branch&&name.EndsWith(".s",StringComparison.Ordinal))name=name.Substring(0,name.Length-2);text.Append(name);
    if(branch)text.Append(' ').Append(index[(int)item.Operand]);
    else if(item.Code.OperandType==OperandType.InlineSwitch)foreach(int target in (int[])item.Operand)text.Append(' ').Append(index[target]);
    else if(item.Code.OperandType==OperandType.InlineString){string value=method.Module.ResolveString((int)item.Operand);text.Append(' ').Append(value.Length).Append(' ').Append(value);}
    else if(IlReader.IsMember(item.Code))
    {
     var member=Named(method,(int)item.Operand);text.Append(' ').Append(Stable(GameSignature.Of(member)));var called=member as MethodBase;
     if(called!=null)
     {
      if(Generated(called)||Generated(called.DeclaringType)){if(called.Module==method.Module){nested.Add(called);if(called.IsConstructor&&called.DeclaringType!=null){var move=called.DeclaringType.GetMethod("MoveNext",GameSignature.Declared);if(move!=null)nested.Add(move);}}}
      else if(callees!=null)callees.Add(called);
     }
    }
    else if(item.Code.OperandType==OperandType.InlineSig)text.Append(" signature");
    else if(item.Operand!=null)text.Append(' ').Append(Convert.ToString(item.Operand,CultureInfo.InvariantCulture));
    text.Append('\n');
   }
   if(depth>=8)return;foreach(var inner in nested)Append(inner,text,seen,callees,depth+1);
  }
 }
}
