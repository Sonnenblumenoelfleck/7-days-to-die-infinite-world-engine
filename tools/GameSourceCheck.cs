// Error-tolerant check of the sources that need the game, for computers without it. Uses the Roslyn library: unlike mcs it goes on
// after a missing class and still binds everything that does not depend on it. Not a build and no proof that the game accepts the code.
using System;using System.Collections.Generic;using System.IO;using System.Linq;using Microsoft.CodeAnalysis;using Microsoft.CodeAnalysis.CSharp;
static class GameSourceCheck
{
 // Consequences of the absent game assembly. They are counted, not hidden.
 static readonly HashSet<string> absent=new HashSet<string>{"CS0246","CS0234","CS0103","CS0115","CS0400","CS1705"};
 static bool Recorded(ISymbol s,string api){return s!=null&&s.DeclaringSyntaxReferences.Any(r=>r.SyntaxTree.FilePath==api);}
 static bool Foreign(ITypeSymbol t){for(int i=0;t!=null&&i<16;i++,t=t.BaseType)if(t.TypeKind==TypeKind.Error||t is INamedTypeSymbol&&((INamedTypeSymbol)t).TypeArguments.Any(x=>x.TypeKind==TypeKind.Error))return true;return false;}
 static bool Unknown(SemanticModel model,SyntaxNode node)
 {
  if(node.Parent is Microsoft.CodeAnalysis.CSharp.Syntax.LockStatementSyntax)return true;// the recorded fields have no usable reference assembly behind them
  var scope=node.AncestorsAndSelf().FirstOrDefault(n=>n is Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax)??node;
  foreach(var n in scope.DescendantNodesAndSelf().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionSyntax>()){var info=model.GetTypeInfo(n);if(Foreign(info.Type))return true;if(info.Type==null&&info.ConvertedType==null&&model.GetSymbolInfo(n).Symbol==null&&n is Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax)return true;}
  return false;
 }
 static int Main(string[] a)
 {
  var refs=new List<MetadataReference>();var defines=new List<string>();var files=new List<string>();string api=null;
  foreach(string x in a)if(x.StartsWith("-r:"))refs.Add(MetadataReference.CreateFromFile(x.Substring(3)));else if(x.StartsWith("-d:"))defines.Add(x.Substring(3));else if(x.StartsWith("-api:"))files.Add(api=x.Substring(5));else files.Add(x);
  var options=new CSharpParseOptions(LanguageVersion.CSharp7_2,preprocessorSymbols:defines);var trees=files.Select(f=>CSharpSyntaxTree.ParseText(File.ReadAllText(f),options,f)).ToArray();
  var own=new Dictionary<string,string>();foreach(string folder in Directory.GetDirectories(".","InfiniteWorld.*").Where(f=>!f.EndsWith("Tests")))foreach(string f in Directory.GetFiles(folder,"*.cs"))foreach(var type in CSharpSyntaxTree.ParseText(File.ReadAllText(f),options,f).GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>().Where(n=>!(n.Parent is Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax)))own[type.Identifier.Text]=f;
  var compilation=CSharpCompilation.Create("check",trees,refs,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));int bad=0,missing=0,open=0;
  foreach(var d in compilation.GetDiagnostics())
  {
   // The game build treats warnings as errors, therefore they count here as well.
   if(d.Severity<DiagnosticSeverity.Warning||d.Location.SourceTree==null||d.Location.SourceTree.FilePath==api||d.Id=="CS1701"||d.Id=="CS1702"||d.Id=="CS8019")continue;
   // A name of our own is never a missing part of the game: its file is not in the list of this build.
   if(absent.Contains(d.Id)){string file,name=d.Location.SourceTree.GetText().ToString(d.Location.SourceSpan);if(own.TryGetValue(name.Split('.')[0],out file)){bad++;Console.WriteLine(d.Location.GetLineSpan()+": "+name+" is declared in "+file+", which this build does not compile");}else missing++;continue;}
   // Whether a recorded field is static and what a base class outside the record offers is not known.
   var node=d.Location.SourceTree.GetRoot().FindNode(d.Location.SourceSpan,false,true);var info=compilation.GetSemanticModel(d.Location.SourceTree).GetSymbolInfo(node);var symbol=info.Symbol??info.CandidateSymbols.FirstOrDefault();
   if(d.Id=="CS0120"||d.Id=="CS0176"||d.Id=="CS1914"){if(symbol is IFieldSymbol&&Recorded(symbol,api)||symbol is IPropertySymbol&&Recorded(symbol,api)){open++;continue;}}
   if(d.Id=="CS0117"||d.Id=="CS1061"){var access=node.AncestorsAndSelf().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax>().FirstOrDefault();var type=access==null?null:compilation.GetSemanticModel(d.Location.SourceTree).GetTypeInfo(access.Expression).Type??compilation.GetSemanticModel(d.Location.SourceTree).GetSymbolInfo(access.Expression).Symbol as ITypeSymbol;if(type!=null&&Recorded(type,api)){open++;Console.WriteLine("  not recorded: "+d.GetMessage());continue;}}
   // An expression whose own parts have an unknown type decides nothing. Instance access and warnings are never explained that way.
   if(d.Severity==DiagnosticSeverity.Error&&d.Id!="CS0120"&&Unknown(compilation.GetSemanticModel(d.Location.SourceTree),node)){open++;continue;}
   bad++;Console.WriteLine(d);
  }
  Console.WriteLine((bad==0?"PASS":"FAIL")+" problems="+bad+" missingGameTypes="+missing+" notDecidable="+open);return bad==0?0:1;
 }
}
