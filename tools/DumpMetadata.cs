using System;
using System.Linq;
using Mono.Cecil;
class DumpMetadata
{
    static void Main(string[] args)
    {
        using(var a=AssemblyDefinition.ReadAssembly(args[0]))
        foreach(var t in a.MainModule.Types.SelectMany(Flatten).Where(t=>args.Skip(1).Any(s=>(s.EndsWith("*")?t.FullName.StartsWith(s.TrimEnd('*')):t.FullName==s))))
        {
            Console.WriteLine("TYPE "+t.FullName+" : "+t.BaseType);
            foreach(var f in t.Fields)Console.WriteLine("FIELD "+f.Attributes+" "+f.FullName+(f.HasConstant?" = "+f.Constant:""));
            foreach(var m in t.Methods)
            {
                string filter=Environment.GetEnvironmentVariable("IWE_METHODS");
                if(!string.IsNullOrEmpty(filter) && !filter.Split(',').Contains(m.Name))continue;
                Console.WriteLine("METHOD "+m.MetadataToken+" "+m.Attributes+" "+m.FullName);
                if(Environment.GetEnvironmentVariable("IWE_DUMP_IL")=="1" && m.HasBody)
                    foreach(var i in m.Body.Instructions)Console.WriteLine("  "+i);
            }
        }
    }
    static System.Collections.Generic.IEnumerable<TypeDefinition> Flatten(TypeDefinition t)
    { yield return t; foreach(var c in t.NestedTypes.SelectMany(Flatten))yield return c; }
}
