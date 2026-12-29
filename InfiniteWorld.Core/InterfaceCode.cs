using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Reflection;
namespace InfiniteWorld.Core
{
 /// <summary>Two metadata tables that reflection does not show: the interfaces a class names itself and its explicit implementations. Read from the file of the assembly; nothing is executed.</summary>
 public sealed class ImplementationTables
 {
  private static readonly Dictionary<string,ImplementationTables> known=new Dictionary<string,ImplementationTables>(StringComparer.Ordinal);
  private readonly Dictionary<int,List<int>> interfaces=new Dictionary<int,List<int>>();private readonly Dictionary<int,List<KeyValuePair<int,int>>> bodies=new Dictionary<int,List<KeyValuePair<int,int>>>();
  private static readonly int[] none=new int[0];private static readonly KeyValuePair<int,int>[] noBodies=new KeyValuePair<int,int>[0];
  public IList<int> Interfaces(int type){List<int> r;return interfaces.TryGetValue(type,out r)?(IList<int>)r:none;}
  /// <summary>Pairs of implementing method and implemented declaration.</summary>
  public IList<KeyValuePair<int,int>> Bodies(int type){List<KeyValuePair<int,int>> r;return bodies.TryGetValue(type,out r)?(IList<KeyValuePair<int,int>>)r:noBodies;}
  public static ImplementationTables Of(Module module)
  {
   string path=module.FullyQualifiedName;lock(known){ImplementationTables r;if(known.TryGetValue(path,out r))return r;r=new ImplementationTables(File.ReadAllBytes(path),module.ModuleVersionId);known.Add(path,r);return r;}
  }
  /// <summary>module: identity of the loaded assembly. Another file at its place is refused, its row numbers would mean other methods.</summary>
  public ImplementationTables(byte[] file,Guid module)
  {
   var m=new MetadataTables(file);if(m.Module!=module)throw new InvalidDataException("The file is not the loaded assembly.");
   int typed=m.Coded(2,2,1,27),method=m.Coded(1,6,10);Func<int,int> type=v=>Token(v,2,2,1,27),code=v=>Token(v,1,6,10);
   for(int i=1;i<=m.Rows(9);i++){int at=m.Row(9,i),size=m.Index(2),owner=2<<24|m.Read(at,size);List<int> list;if(!interfaces.TryGetValue(owner,out list))interfaces.Add(owner,list=new List<int>());list.Add(type(m.Read(at+size,typed)));}
   for(int i=1;i<=m.Rows(25);i++){int at=m.Row(25,i),size=m.Index(2),owner=2<<24|m.Read(at,size);List<KeyValuePair<int,int>> list;if(!bodies.TryGetValue(owner,out list))bodies.Add(owner,list=new List<KeyValuePair<int,int>>());list.Add(new KeyValuePair<int,int>(code(m.Read(at+size,method)),code(m.Read(at+size+method,method))));}
  }
  private static int Token(int value,int bits,params int[] tables){int kind=value&(1<<bits)-1;if(kind>=tables.Length||value>>bits==0)throw new FormatException("Damaged metadata reference");return tables[kind]<<24|value>>bits;}
 }
 /// <summary>The code behind an interface method could not be determined with certainty.</summary>
 public sealed class UnclearImplementationException:Exception{public UnclearImplementationException(string message):base(message){}}
 /// <summary>
 /// Which method a class runs for an interface method. Takes the place of Type.GetInterfaceMap: Mono 6.12 ends with a segmentation fault there when the interface
 /// has a static method, as interfaces with default code do. Rules as in ECMA-335 II.12.2 and Mono. Every answer is found, missing or refused; none is guessed.
 /// </summary>
 public static class InterfaceCode
 {
  private const BindingFlags Members=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly;
  /// <summary>Methods of an interface that a class must provide. Static and private helper methods are none.</summary>
  public static IEnumerable<MethodInfo> Required(Type contract){return contract.GetMethods(Members).Where(m=>m.IsVirtual);}
  /// <summary>The method behind "wanted" of this interface in this class, possibly abstract or default code of an interface. Null if there is none.</summary>
  /// <exception cref="UnclearImplementationException">More than one method would fit, or the metadata cannot be read.</exception>
  public static MethodInfo Find(Type type,Type contract,MethodInfo wanted)
  {
   var found=InClass(type,contract,wanted);return found??InInterfaces(type,contract,wanted);
  }
  private static MethodInfo InClass(Type type,Type contract,MethodInfo wanted)
  {
   var parent=type.BaseType;var inherited=parent!=null&&parent.GetInterfaces().Any(i=>Same(i,contract))?InClass(parent,contract,wanted):null;
   var stated=Explicit(type,d=>d.MetadataToken==wanted.MetadataToken&&d.Module==wanted.Module&&Same(d.DeclaringType,contract),wanted);if(stated!=null)return stated;
   if(inherited!=null)inherited=Override(type,inherited);
   if(inherited!=null&&!Names(type,contract))return inherited;
   // A class that names the interface again offers its own methods first; what it does not have stays as in its base class.
   var own=Offered(type,wanted);if(own!=null)return own;if(inherited!=null)return inherited;
   for(var t=parent;t!=null;t=t.BaseType){own=Offered(t,wanted);if(own!=null){for(var chain=Below(type,t);chain.Count>0;)own=Override(chain.Pop(),own);return own;}}
   return null;
  }
  // Default code: of the interface itself, or of a derived interface that implements it. The most derived one counts.
  private static MethodInfo InInterfaces(Type type,Type contract,MethodInfo wanted)
  {
   var found=new List<MethodInfo>();foreach(var i in type.GetInterfaces()){var body=Explicit(i,d=>d.MetadataToken==wanted.MetadataToken&&d.Module==wanted.Module&&Same(d.DeclaringType,contract),wanted);if(body!=null)found.Add(body);}
   if(found.Count==0)return wanted.IsAbstract?null:wanted;
   var last=found.Where(m=>!found.Any(o=>!ReferenceEquals(o,m)&&o.DeclaringType.GetInterfaces().Any(i=>Same(i,m.DeclaringType)))).ToArray();if(last.Length==1)return last[0];throw Unclear(type,wanted,"several interfaces have default code");
  }
  /// <summary>The method of the base class that this one overrides, or null.</summary>
  public static MethodInfo Overridden(MethodInfo method)
  {
   if(!method.IsVirtual||(method.Attributes&MethodAttributes.VtableLayoutMask)==MethodAttributes.NewSlot)return null;
   for(var t=method.DeclaringType.BaseType;t!=null;t=t.BaseType){var fits=t.GetMethods(Members).Where(m=>m.IsVirtual&&m.Name==method.Name&&SameSignature(m,method)).ToArray();if(fits.Length>1)throw Unclear(t,method,"several methods have this signature");if(fits.Length==1)return fits[0];}
   return null;
  }
  /// <summary>Whether both occupy the same place: one overrides the other, directly or through further classes.</summary>
  public static bool SamePlace(MethodInfo a,MethodInfo b){a=First(a);b=First(b);return a.MetadataToken==b.MetadataToken&&a.Module==b.Module&&Same(Open(a.DeclaringType),Open(b.DeclaringType));}
  private static MethodInfo First(MethodInfo m){for(;;){var up=Overridden(m);if(up==null)return m;m=up;}}
  private static Type Open(Type t){return t.IsGenericType?t.GetGenericTypeDefinition():t;}
  private static Stack<Type> Below(Type type,Type root){var chain=new Stack<Type>();for(var t=type;t!=null&&!Same(t,root);t=t.BaseType)chain.Push(t);return chain;}
  // The inherited method, or what this class puts in its place.
  private static MethodInfo Override(Type type,MethodInfo inherited)
  {
   if(inherited.DeclaringType.IsInterface)return inherited;var stated=Explicit(type,d=>d is MethodInfo&&!d.DeclaringType.IsInterface&&SamePlace((MethodInfo)d,inherited),inherited);if(stated!=null)return stated;
   var own=type.GetMethods(Members).Where(m=>m.IsVirtual&&m.Name==inherited.Name&&(m.Attributes&MethodAttributes.VtableLayoutMask)==MethodAttributes.ReuseSlot&&SameSignature(m,inherited)&&SamePlace(m,inherited)).ToArray();
   if(own.Length>1)throw Unclear(type,inherited,"several methods override it");return own.Length==1?own[0]:inherited;
  }
  private static MethodInfo Offered(Type type,MethodInfo wanted)
  {
   var fits=type.GetMethods(Members).Where(m=>m.IsVirtual&&m.IsPublic&&m.Name==wanted.Name&&SameSignature(m,wanted)).ToArray();if(fits.Length>1)throw Unclear(type,wanted,"several methods have this signature");return fits.Length==1?fits[0]:null;
  }
  // Whether the class names the interface itself, directly or through one that inherits it.
  private static bool Names(Type type,Type contract)
  {
   foreach(int token in Tables(type).Interfaces(Open(type).MetadataToken)){var i=Resolve(type,()=>type.Module.ResolveType(token,Arguments(type),null));if(Same(i,contract)||i.GetInterfaces().Any(x=>Same(x,contract)))return true;}return false;
  }
  private static MethodInfo Explicit(Type type,Func<MethodBase,bool> declares,MethodInfo wanted)
  {
   MethodInfo found=null;
   foreach(var row in Tables(type).Bodies(Open(type).MetadataToken))
   {
    var declared=Resolve(type,()=>type.Module.ResolveMethod(row.Value,Arguments(type),null));if(!declares(declared))continue;
    var body=Resolve(type,()=>type.Module.ResolveMethod(row.Key,Arguments(type),null)) as MethodInfo;if(body!=null&&body.DeclaringType!=type&&Open(body.DeclaringType)==Open(type))body=type.GetMethods(Members).FirstOrDefault(m=>m.MetadataToken==body.MetadataToken);
    if(body==null||!SameSignature(body,wanted))throw Unclear(type,wanted,"its explicit implementation does not fit");if(found!=null&&found.MetadataToken!=body.MetadataToken)throw Unclear(type,wanted,"several explicit implementations");found=body;
   }
   return found;
  }
  private static Type[] Arguments(Type t){return t.IsGenericType?t.GetGenericArguments():null;}
  private static ImplementationTables Tables(Type type){try{return ImplementationTables.Of(type.Module);}catch(Exception e)when(FaultPolicy.Handleable(e)){throw new UnclearImplementationException("metadata of "+type.Module.Name+" cannot be read: "+e.Message);}}
  private static T Resolve<T>(Type type,Func<T> read)where T:class
  {
   T r;try{r=read();}catch(Exception e)when(FaultPolicy.Handleable(e)){throw new UnclearImplementationException("a reference of "+GameSignature.Name(type)+" cannot be resolved: "+e.GetType().Name+": "+e.Message);}
   if(r==null)throw new UnclearImplementationException("a reference of "+GameSignature.Name(type)+" cannot be resolved");return r;
  }
  private static UnclearImplementationException Unclear(Type type,MethodInfo wanted,string why){return new UnclearImplementationException(GameSignature.Of(wanted)+" in "+GameSignature.Name(type)+": "+why);}
  /// <summary>Same parameters, result, number of type parameters and modifiers. Names are not compared.</summary>
  public static bool SameSignature(MethodInfo a,MethodInfo b)
  {
   if(a.IsStatic!=b.IsStatic||(a.IsGenericMethodDefinition?a.GetGenericArguments().Length:0)!=(b.IsGenericMethodDefinition?b.GetGenericArguments().Length:0))return false;
   var x=a.GetParameters();var y=b.GetParameters();if(x.Length!=y.Length||!Same(a.ReturnParameter,b.ReturnParameter))return false;for(int i=0;i<x.Length;i++)if(!Same(x[i],y[i]))return false;return true;
  }
  private static bool Same(ParameterInfo a,ParameterInfo b){return Same(a.ParameterType,b.ParameterType)&&Same(a.GetRequiredCustomModifiers(),b.GetRequiredCustomModifiers())&&Same(a.GetOptionalCustomModifiers(),b.GetOptionalCustomModifiers());}
  private static bool Same(Type[] a,Type[] b){if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(!Same(a[i],b[i]))return false;return true;}
  /// <summary>Equal types; type parameters of two methods are equal at the same position.</summary>
  public static bool Same(Type a,Type b)
  {
   if(a==b)return true;if(a==null||b==null)return false;
   if(a.IsGenericParameter||b.IsGenericParameter)return a.IsGenericParameter&&b.IsGenericParameter&&a.DeclaringMethod!=null&&b.DeclaringMethod!=null&&a.GenericParameterPosition==b.GenericParameterPosition;
   if(a.HasElementType||b.HasElementType)return a.IsArray==b.IsArray&&a.IsByRef==b.IsByRef&&a.IsPointer==b.IsPointer&&a.HasElementType&&b.HasElementType&&(!a.IsArray||a.GetArrayRank()==b.GetArrayRank())&&Same(a.GetElementType(),b.GetElementType());
   return a.IsGenericType&&b.IsGenericType&&a.GetGenericTypeDefinition()==b.GetGenericTypeDefinition()&&Same(a.GetGenericArguments(),b.GetGenericArguments());
  }
 }
}
