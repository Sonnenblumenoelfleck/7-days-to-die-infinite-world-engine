using System;using System.Collections.Generic;using System.Globalization;using System.Linq;using System.Reflection;using System.Reflection.Emit;using System.Security.Cryptography;using System.Text;using System.Text.RegularExpressions;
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
     var member=IlReader.Resolve(method,(int)item.Operand);text.Append(' ').Append(Stable(GameSignature.Of(member)));var called=member as MethodBase;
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
