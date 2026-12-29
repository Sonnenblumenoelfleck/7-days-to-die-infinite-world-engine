// TEST FIXTURE. Every method returns itself, so the tests can ask the running program which one an interface call really reaches.
using System;using System.Collections.Generic;using System.Reflection;
namespace Cases
{
 public interface IPlain{MethodBase A();MethodBase B(int x);MethodBase B(string x);MethodBase B(ref int x);MethodBase B(int[] x);MethodBase B(int[,] x);}
 public class Implicit:IPlain{public MethodBase A(){return MethodBase.GetCurrentMethod();}public MethodBase B(int x){return MethodBase.GetCurrentMethod();}public MethodBase B(string x){return MethodBase.GetCurrentMethod();}public MethodBase B(ref int x){return MethodBase.GetCurrentMethod();}public MethodBase B(int[] x){return MethodBase.GetCurrentMethod();}public MethodBase B(int[,] x){return MethodBase.GetCurrentMethod();}}
 // Public methods of the same name are not the implementation here.
 public class Explicit:IPlain{public MethodBase A(){return null;}public MethodBase B(int x){return null;}MethodBase IPlain.A(){return MethodBase.GetCurrentMethod();}MethodBase IPlain.B(int x){return MethodBase.GetCurrentMethod();}MethodBase IPlain.B(string x){return MethodBase.GetCurrentMethod();}MethodBase IPlain.B(ref int x){return MethodBase.GetCurrentMethod();}MethodBase IPlain.B(int[] x){return MethodBase.GetCurrentMethod();}MethodBase IPlain.B(int[,] x){return MethodBase.GetCurrentMethod();}}
 public interface IOne{MethodBase M();}public interface ITwo{MethodBase M();}public interface IDerived:IOne{MethodBase N();}
 public class Both:IOne,ITwo{MethodBase IOne.M(){return MethodBase.GetCurrentMethod();}public MethodBase M(){return MethodBase.GetCurrentMethod();}}
 public abstract class Base:IDerived{public abstract MethodBase M();public virtual MethodBase N(){return MethodBase.GetCurrentMethod();}}
 public class Middle:Base{public override MethodBase M(){return MethodBase.GetCurrentMethod();}}
 public class Leaf:Middle{public override MethodBase M(){return MethodBase.GetCurrentMethod();}public override MethodBase N(){return MethodBase.GetCurrentMethod();}}
 // "new" hides the method of the base class and does not take its place, not even through an override further down.
 public class Hiding:Middle{public new virtual MethodBase N(){return null;}}
 public class HidingLeaf:Hiding{public override MethodBase N(){return null;}}
 // Naming the interface again does take its place.
 public class Again:Middle,IDerived{public new MethodBase N(){return MethodBase.GetCurrentMethod();}}
 public class AgainLeaf:Again{}
 public class ExplicitBase:IOne{MethodBase IOne.M(){return MethodBase.GetCurrentMethod();}public MethodBase M(){return null;}}
 public class AgainNothing:ExplicitBase,IOne{}
 // The implementation comes from a base class that does not know the interface.
 public class Stranger{public virtual MethodBase M(){return MethodBase.GetCurrentMethod();}}public class StrangerMiddle:Stranger{public override MethodBase M(){return MethodBase.GetCurrentMethod();}}
 public class Adopted:StrangerMiddle,IOne{}
 public interface IBox<T>{MethodBase Put(T x);MethodBase Put(List<T> x);MethodBase Map<U>(U a,Dictionary<T,U[]> b);MethodBase Map<U,V>(U a,V b);}
 public class Box<T>:IBox<T>{public virtual MethodBase Put(T x){return MethodBase.GetCurrentMethod();}MethodBase IBox<T>.Put(List<T> x){return MethodBase.GetCurrentMethod();}public MethodBase Map<U>(U a,Dictionary<T,U[]> b){return MethodBase.GetCurrentMethod();}public MethodBase Map<U,V>(U a,V b){return MethodBase.GetCurrentMethod();}}
 public class TextBox:Box<string>{public override MethodBase Put(string x){return MethodBase.GetCurrentMethod();}}
 // One generic interface twice, with different arguments.
 public class Twice:IBox<int>,IBox<string>
 {
  public MethodBase Put(int x){return MethodBase.GetCurrentMethod();}public MethodBase Put(string x){return MethodBase.GetCurrentMethod();}public MethodBase Put(List<int> x){return MethodBase.GetCurrentMethod();}MethodBase IBox<string>.Put(List<string> x){return MethodBase.GetCurrentMethod();}
  public MethodBase Map<U>(U a,Dictionary<int,U[]> b){return MethodBase.GetCurrentMethod();}public MethodBase Map<U>(U a,Dictionary<string,U[]> b){return MethodBase.GetCurrentMethod();}public MethodBase Map<U,V>(U a,V b){return MethodBase.GetCurrentMethod();}
 }
 public class Outer<A>{public class Inner<B>:IBox<KeyValuePair<A,B>>{public MethodBase Put(KeyValuePair<A,B> x){return MethodBase.GetCurrentMethod();}MethodBase IBox<KeyValuePair<A,B>>.Put(List<KeyValuePair<A,B>> x){return MethodBase.GetCurrentMethod();}public MethodBase Map<U>(U a,Dictionary<KeyValuePair<A,B>,U[]> b){return MethodBase.GetCurrentMethod();}public MethodBase Map<U,V>(U a,V b){return MethodBase.GetCurrentMethod();}}}
 public class Nested:Outer<int>.Inner<List<string>>{}
}
