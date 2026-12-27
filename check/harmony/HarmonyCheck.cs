// Runs real plugins with the manager outside the game: do plugins built with an older and a newer Harmony work together?
// HarmonyCheck.exe <folder with the manager> <Plugins folder> <game folder>
using System.Reflection; using System.Runtime.CompilerServices; using System.Runtime.Loader;
static class C {
 const BindingFlags All=BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic, F=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static void Main(string[] a){
  AssemblyLoadContext.Default.Resolving+=(c,n)=>{var f=Path.Combine(a[2],n.Name+".dll"); return File.Exists(f)?c.LoadFromAssemblyPath(f):null;};
  File.WriteAllText(Path.Combine(a[0],"folder.txt"),a[1]); File.Delete(Path.Combine(a[0],"PluginManager.log"));
  // The plugins with the old Harmony start first and use it, as in the game. The others are turned on after that.
  var later=Directory.GetDirectories(a[1]).Where(d=>AssemblyName.GetAssemblyName(Path.Combine(d,"0Harmony.dll")).Version>new Version(2,3,6,0)).ToList();
  File.WriteAllLines(Path.Combine(a[0],"ticked.txt"),Directory.GetDirectories(a[1]).Except(later).Select(d=>Path.GetFileName(d)!));
  var ht=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(a[2],"VRage.Core.dll")).GetType("Keen.VRage.Core.Plugins.PluginHost")!;
  var host=RuntimeHelpers.GetUninitializedObject(ht); ht.GetField("Plugins")!.SetValue(host,Activator.CreateInstance(ht.GetField("Plugins")!.FieldType)); ht.GetField("Args")!.SetValue(host,Array.Empty<string>());
  var asm=Assembly.LoadFrom(Path.Combine(a[0],"SE2POVPluginManager.dll")); Activator.CreateInstance(asm.GetType("SE2POVPluginManager.PluginManager")!,host);
  var sw=asm.GetType("SE2POVPluginManager.PluginSwitch")!;
  foreach(var p in ((System.Collections.IEnumerable)ht.GetField("Plugins")!.GetValue(host)!).Cast<object>().Select(x=>x.GetType().Assembly).ToList()) Compile(p);
  foreach(var d in later){ var dll=Directory.GetFiles(d,"*.dll").First(f=>!f.EndsWith("0Harmony.dll")); sw.GetMethod("Set",F)!.Invoke(null,new object[]{Path.GetFileName(d)!,dll,true,false}); Compile(Assembly.LoadFrom(dll)); }
  var list=asm.GetType("SE2POVPluginManager.PluginFinder")!; using var web=new HttpClient(); var pub=list.GetMethod("Read",F)!.Invoke(null,new object[]{web.GetStringAsync((string)list.GetField("Address",F)!.GetValue(null)!).Result});
  foreach(var d in Directory.GetDirectories(a[1])) Console.WriteLine($"before ticking {Path.GetFileName(d)}: {sw.GetMethod("NeedsNewerHarmony",F,new[]{typeof(string)})!.Invoke(null,new object[]{Directory.GetFiles(d,"*.dll").First(f=>!f.EndsWith("0Harmony.dll"))})??"fits"}  | public list: {list.GetMethod("About",F)!.Invoke(null,new object?[]{Path.GetFileName(d),pub})??"not found"}");
  foreach(var h in AppDomain.CurrentDomain.GetAssemblies().Where(x=>x.GetName().Name=="0Harmony")) Console.WriteLine($"Harmony {h.GetName().Version} {h.Location}");
  // Harmony itself: put a change in and take it out.
  var hs=AppDomain.CurrentDomain.GetAssemblies().First(x=>x.GetName().Name=="0Harmony"); var H=Activator.CreateInstance(hs.GetType("HarmonyLib.Harmony")!,"check")!; var hm=Activator.CreateInstance(hs.GetType("HarmonyLib.HarmonyMethod")!,typeof(C).GetMethod("After",F))!;
  var t=typeof(C).GetMethod("Number",F)!; H.GetType().GetMethod("Patch")!.Invoke(H,new object?[]{t,null,hm,null,null}); int on=Number(); H.GetType().GetMethod("Unpatch",new[]{typeof(MethodBase),typeof(MethodInfo)})!.Invoke(H,new object[]{t,typeof(C).GetMethod("After",F)!}); Console.WriteLine($"change in: {on==2}, out again: {Number()==1}");
  Console.WriteLine(File.ReadAllText(Path.Combine(a[0],"PluginManager.log"))); Environment.Exit(0);
 }
 [MethodImpl(MethodImplOptions.NoInlining)] static int Number()=>1; static void After(ref int __result)=>__result=2;
 // Every method is compiled: one that calls something Harmony no longer has shows up here.
 static void Compile(Assembly p){ int ok=0; var bad=new List<string>();
  foreach(var t in p.GetTypes()) foreach(var m in t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All))){ if(m.IsAbstract||m.ContainsGenericParameters||t.ContainsGenericParameters||m.GetMethodBody()==null) continue;
   try{ RuntimeHelpers.PrepareMethod(m.MethodHandle); ok++; }catch(Exception e){ bad.Add($"{t.Name}.{m.Name}: {e.Message.Split('\n')[0]}"); } }
  Console.WriteLine($"{p.GetName().Name}: {ok} methods compiled, {bad.Count} failed"); foreach(var b in bad.Take(4)) Console.WriteLine("   "+b); }
}
