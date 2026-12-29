// TEST FIXTURE. C# 7 has no interfaces with static methods or default code, as the game has them (IChunkAccess). InterfaceTests turns this file into one:
// the methods marked below get the code and the kind of a donor. Every number names the method that returned it.
public static class Constants{public const int cVersionMajor=3,cVersionMinor=4,cVersionBuild=10;}
public interface IAccess
{
 int Get(int x);
 int Usual(int x); // default code from Donor.Usual
 int Helper(int x);// static, from Donor.Helper
}
public interface ILeft:IAccess{int Left(int x);}  // explicit implementation of IAccess.Get, from LeftDonor
public interface IRight:IAccess{int Right(int x);}// the same from RightDonor in the variant "ambiguous"
#if MISSING
// Without its explicit implementation, which goes to ILeft, nothing is left that could answer.
public class LeftDonor:IAccess{int IAccess.Get(int x){return 30;}public int Get(int x){return 31;}public int Usual(int x){return 32;}public int Helper(int x){return 33;}}
#else
public class LeftDonor:IAccess{int IAccess.Get(int x){return 30;}public virtual int Get(int x){return 31;}public int Usual(int x){return 32;}public int Helper(int x){return 33;}}
#endif
public class RightDonor:IAccess{int IAccess.Get(int x){return 40;}public virtual int Get(int x){return 41;}public int Usual(int x){return 42;}public int Helper(int x){return 43;}}
public class Donor
{
#if DEFAULT
 public int Usual(int x){return 11;}
#else
 public int Usual(int x){return 10;}
#endif
 public static int Helper(int x){return 20;}
}
public class World:IAccess
{
#if CHANGED
 public int Get(int x){return 51;}
#else
 public int Get(int x){return 50;}
#endif
 public int Usual(int x){return 52;}public int Helper(int x){return 53;}
}
// Its Get stops being virtual, so only the default code of the interfaces is left.
public class Both:ILeft,IRight{public int Get(int x){return 60;}public int Usual(int x){return 61;}public int Helper(int x){return 62;}public int Left(int x){return 63;}public int Right(int x){return 64;}}
#if ADDED
public class More:IAccess{public int Get(int x){return 70;}public int Usual(int x){return 71;}public int Helper(int x){return 72;}}
#endif
public static class User{public static int Run(IAccess a){return a.Get(1);}}
