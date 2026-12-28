// TEST FIXTURE. A base library of another Mono: the marker "in" of the ReadOnlySpan indexer is missing. The one with the marker is written by CompatibilityTests.
public struct FixtureSpan<T>
{
#if STATIC_LIBRARY
 public static ref T At(int x){return ref new T[1][0];}
#else
 public ref T At(int x){return ref new T[1][0];}
#endif
#if AMBIGUOUS
 public T At(string x){return default(T);}
#endif
}
