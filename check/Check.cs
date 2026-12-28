using System.Reflection; using System.Runtime.Loader; using Avalonia; using Avalonia.Controls; using Avalonia.Headless; using Avalonia.Media; using Avalonia.VisualTree; using Avalonia.LogicalTree; using Avalonia.Threading; using Avalonia.Interactivity;
#pragma warning disable
static class Entry { static void Main(string[] a){ AssemblyLoadContext.Default.Resolving+=(c,n)=>{var f=Path.Combine(P.G,n.Name+".dll"); return File.Exists(f)?c.LoadFromAssemblyPath(Path.GetFullPath(f)):null;}; if(a.Length>1&&a[1].StartsWith("update")) Upd(a[0],a[1]=="update2"); else if(a.Length>1&&a[1]=="next") Two(a[0]); else if(a.Length>1) Del(a[0]); else Go(a[0]); }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Upd(string h,bool second)=>P.Update(h,second);
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Del(string h)=>P.Delete(h);
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Two(string h)=>DeleteCheck.Second(AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(h,"SE2POVPluginManager.dll"))),h);
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Go(string h)=>P.Run(h); }
static class P { 
 public static string G=Environment.GetEnvironmentVariable("SE2_GAME")!; static int bad; static string Real="";
 static void Ok(string w,bool b){ Console.WriteLine((b?"PASS ":"FAIL ")+w); if(!b)bad++; }
 static void Wait(Func<bool> f){ var t=DateTime.Now; while(!f()&&(DateTime.Now-t).TotalSeconds<25){ Dispatcher.UIThread.RunJobs(); Thread.Sleep(50);} Dispatcher.UIThread.RunJobs(); }
 static void Find(Control c,Window win,Assembly asm,int w,int h){
  var F=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public; var pf=asm.GetType("SE2POVPluginManager.PluginFinder")!; var addr=pf.GetField("Address",F)!; var real=Real; Wait(()=>pf.GetField("_waiting",F)!.GetValue(null)==null);
  IEnumerable<T> Vis<T>() where T:Control => c.GetVisualDescendants().OfType<T>().Where(x=>x.IsEffectivelyVisible);
  StackPanel? Wall()=>Vis<ScrollViewer>().Select(x=>(x.Content as Panel)?.Children.OfType<StackPanel>().FirstOrDefault()).FirstOrDefault(x=>x!=null); StackPanel Rows()=>Wall()!;
  bool Says(string s)=>Vis<TextBlock>().Any(t=>(t.Text??"").Contains(s));
  void Click(string n){ var b=Vis<Button>().Single(x=>x.Content as string==n); b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs(); }
  var rem="Not tested. May not work with your game version or other plugins. Plugins have full access to your PC. Scan every download for viruses and threats before you use it. Use at your own risk.";
  Ok("reminder not on My plugins",!Says("Not tested."));
  pf.GetField("_list",F)!.SetValue(null,null); addr.SetValue(null,"http://127.0.0.1:9/none"); Click("Find plugins"); Ok("says it is getting the list",Says("Getting the list"));
  Wait(()=>Says("could not be opened")); Ok("offline: says so",Says("could not be opened")); Ok("reminder shown, word for word",Vis<TextBlock>().Any(t=>t.Text==rem));
  Click("My plugins"); Ok("My plugins still works offline",Vis<CheckBox>().Any()&&Vis<Button>().Any(b=>b.Content as string=="Apply"));
  addr.SetValue(null,real); Click("Find plugins"); Wait(()=>Wall() is {Children.Count:>0});
  var wall=Rows(); var cs=wall.Children.ToList(); string Name(Control k)=>k.GetVisualDescendants().OfType<TextBlock>().First().Text!;
  void Press(Control k){ var at=k.TranslatePoint(new Point(3,3),win)!.Value; k.RaiseEvent(new Avalonia.Input.PointerPressedEventArgs(k,new Avalonia.Input.Pointer(1,Avalonia.Input.PointerType.Mouse,true),win,at,0,new Avalonia.Input.PointerPointProperties(),Avalonia.Input.KeyModifiers.None)); Dispatcher.UIThread.RunJobs(); }
  Console.WriteLine($"-- list: {cs.Count} cards"); Ok("opening again gets the real list",cs.Count>20);
  Ok("alphabetical",cs.Select(Name).SequenceEqual(cs.Select(Name).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)));
  Ok("one plugin per line, full width",Enumerable.Range(1,cs.Count-1).All(i=>cs[i].Bounds.Y>=cs[i-1].Bounds.Bottom-0.5)&&cs.All(k=>k.Bounds.Width==wall.Bounds.Width));
  Ok("nothing sticks out sideways or overlaps",cs.All(k=>{var g=(Grid)((Border)k).Child!; return g.Children.All(z=>z.Bounds.Right<=g.Bounds.Width+0.5&&z.Bounds.Bottom<=g.Bounds.Height+0.5)&&Enumerable.Range(1,4).All(i=>g.Children[i].Bounds.X>=g.Children[i-1].Bounds.Right-0.5);}));
  Ok("tags stay in their column",cs.All(k=>((Grid)((Border)k).Child!).Children[1].GetVisualDescendants().OfType<TextBlock>().All(t=>t.Bounds.Right<=120.5)));
  Ok("column names above their columns",((Grid)((Border)cs[0]).Child!).Children.Zip(((Grid)Head("Plugin").Parent!).Children).All(z=>Math.Abs(z.First.TranslatePoint(new Point(0,0),win)!.Value.X-z.Second.TranslatePoint(new Point(0,0),win)!.Value.X)<1));
  Console.WriteLine($"-- {cs.Count(k=>k.Bounds.Bottom<=Vis<ScrollViewer>().First(x=>x.GetVisualDescendants().Contains(wall)).Viewport.Height)} plugins fit without scrolling");
  string Cell(Control k,int i)=>((Grid)((Border)k).Child!).Children[i] is TextBlock t?t.Text??"":string.Concat(((Grid)((Border)k).Child!).Children[i].GetVisualDescendants().OfType<TextBlock>().Select(x=>x.Text));
  List<string> Now(int i)=>wall.Children.Select(k=>Cell(k,i)).ToList(); Border Head(string n)=>Vis<Border>().Where(b=>b.Child is StackPanel q&&q.Children.Count==2&&q.Children[0] is TextBlock t&&t.Text==n&&q.Children[1] is Avalonia.Controls.Shapes.Path).First();
  List<Avalonia.Controls.Shapes.Path> Arrows()=>new[]{"Plugin","Tags","About","Date","Version"}.Select(n=>(Avalonia.Controls.Shapes.Path)((StackPanel)Head(n).Child!).Children[1]).ToList(); string Bright()=>string.Join(",",Arrows().Select(a=>a.Opacity==1?1:0));
  Ok("an arrow on every column from the start, Plugin bright",Arrows().All(a=>a.Data!=null&&a.Bounds.Width>0&&a.Fill!=null)&&Bright()=="1,0,0,0,0");
  Ok("lines between the plugins, light and dark in turn",wall.Spacing==1&&wall.Background!=null&&Enumerable.Range(1,cs.Count-1).All(i=>((SolidColorBrush)((Border)cs[i]).Background!).Color!=((SolidColorBrush)((Border)cs[i-1]).Background!).Color&&((SolidColorBrush)((Border)cs[i]).Background!).Color!=((SolidColorBrush)wall.Background!).Color));
  Press(Head("Date")); var ds=Now(3); Ok("Date arrow bright",Bright()=="0,0,0,1,0"); Ok("click on Date: newest first",ds.Where(x=>x!="").SequenceEqual(ds.Where(x=>x!="").OrderByDescending(x=>x))); Press(Head("Date")); ds=Now(3); Ok("again: oldest first, none without a date in front",ds.Where(x=>x!="").SequenceEqual(ds.Where(x=>x!="").OrderBy(x=>x))&&ds[0]!="");
  bool Yel(Control k)=>((TextBlock)((Grid)((Border)k).Child!).Children[3]).Foreground is SolidColorBrush b&&b.Color==Color.FromRgb(255,210,63); var lim=DateTime.UtcNow.AddMonths(-6).ToString("yyyy-MM-dd"); Console.WriteLine($"-- yellow: {string.Join(", ",cs.Where(Yel).Select(k=>Name(k)+" "+Cell(k,3)))}"); Ok("date yellow when older than 6 months, others not",cs.Any(Yel)&&cs.Where(k=>Cell(k,3)!=lim).All(k=>Yel(k)==(Cell(k,3)!=""&&string.CompareOrdinal(Cell(k,3),lim)<0)));
  Press(Head("Tags")); var ts=Now(1); Ok("click on Tags: plugins with tags first",ts[0]!=""&&ts.SkipWhile(x=>x!="").All(x=>x=="")); Press(Head("Version")); Press(Head("About")); Ok("sorting loses no plugin",wall.Children.Count==cs.Count&&wall.Children.Distinct().Count()==cs.Count);
  Press(Head("Plugin")); Ok("click on Plugin: alphabetical again",wall.Children.SequenceEqual(cs)); Press(Head("Plugin")); Ok("again: Z to A",wall.Children.Select(Name).SequenceEqual(cs.Select(Name).Reverse())); Press(Head("Plugin"));
  var old=cs.SelectMany(k=>k.GetVisualDescendants().OfType<Border>()).First(b=>b.Child is TextBlock t&&(t.Text??"").StartsWith("+ ")); int Lines()=>Vis<TextBlock>().Count(); int before=Lines(); Press(old); Ok("older versions open in place, not the plugin's page",Lines()>before&&wall.IsEffectivelyVisible); Press(old); Ok("and close again",Lines()==before);
  Ok("tags as [tag][tag]",Now(1).Any(x=>x.Contains("[harmony][se2-plugin]")));
  Ok("no Apply here",!Vis<Button>().Any(b=>b.Content as string=="Apply")); Ok("reminder above the bottom edge, left of Close",Vis<TextBlock>().Where(t=>t.Text==rem).All(t=>t.TranslatePoint(new Point(t.Bounds.Width,t.Bounds.Height),win)!.Value is var q&&q.Y<=h&&q.X<=Vis<Button>().Single(b=>b.Content as string=="Close").TranslatePoint(new Point(0,0),win)!.Value.X));
  var s=Vis<TextBox>().Single(); s.Text="greendas THRUST"; Dispatcher.UIThread.RunJobs(); Ok("search by author and name",cs.Count(x=>x.IsVisible) is >0 and <5); s.Text="zzzzq"; Dispatcher.UIThread.RunJobs(); Ok("search without match says so",Says("No plugin found")); s.Text=""; Dispatcher.UIThread.RunJobs();
  var sv=Vis<ScrollViewer>().First(x=>x.GetVisualDescendants().Contains(wall)); sv.Offset=new Vector(0,400); Dispatcher.UIThread.RunJobs();
  Press(cs.Single(k=>Name(k)=="WormholeDrive"));
  Ok("click shows the plugin",Says("Versions")&&Says("by skyehosting")&&Says("[wormhole]"));
  var dates=Vis<TextBlock>().Select(t=>System.Text.RegularExpressions.Regex.Match(t.Text??"",@"\d{4}-\d\d-\d\d  \d\d:\d\d$")).Where(m=>m.Success).Select(m=>m.Value).ToList(); Console.WriteLine($"-- {dates.Count} versions, first {dates[0]}, last {dates[^1]}");
  Ok("all versions, newest on top",dates.Count>=40&&dates.SequenceEqual(dates.OrderByDescending(x=>x)));
  Ok("no old-file line on a new plugin",!Says("Older file,"));
  Ok("reminder shown here too",Vis<TextBlock>().Any(t=>t.Text==rem)); Ok("button to the author's page",Vis<Button>().Any(b=>b.Content as string=="Open author's page"));
  Click("Back"); Press(cs.First(Yel)); Ok("old-file line on an old plugin",Says("Older file, may not work with the current game version.")); sv.Offset=new Vector(0,400);
  Click("Back"); Ok("Back keeps the place in the list",wall.IsEffectivelyVisible&&sv.Offset.Y==400); Click("My plugins");
  var read=pf.GetMethod("Read",F)!; int N(string j)=>((System.Collections.ICollection)read.Invoke(null,new object[]{j})!).Count;
  Ok("entries with a wrong address or no name are left out",N("""{"plugins":[null,{"name":"a","page":"file:///C:/x.exe"},{"name":"b","page":"https://github.com.evil.com/a/b"},{"page":"https://github.com/a/b"},{"name":"ok","page":"https://github.com/a/b"}]}""")==1);
  bool threw=false; try{N("{}");}catch{threw=true;} Ok("a file without a list is refused",threw);
 }
 public static void Update(string home,bool second){ AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=true}).SetupWithoutStarting(); typeof(Design).GetProperty("IsDesignMode",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.SetValue(null,true); UpdateCheck.Run(AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(home,"SE2POVPluginManager.dll"))),home,Path.GetFullPath(Path.Combine(home,"..","tiny")),Ok,second); Console.WriteLine(bad==0?"ALL PASSED":bad+" FAILED"); }
 public static void Delete(string home){ AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=true}).SetupWithoutStarting(); typeof(Design).GetProperty("IsDesignMode",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.SetValue(null,true); var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(home,"SE2POVPluginManager.dll"))); asm.GetType("SE2POVPluginManager.PluginFinder")!.GetField("Address",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.SetValue(null,"http://127.0.0.1:9/none"); DeleteCheck.Run(asm,home,Ok,Wait); Console.WriteLine(bad==0?"ALL PASSED":bad+" FAILED"); }
 public static void Run(string home){
  AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=true}).SetupWithoutStarting();
  var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(home,"SE2POVPluginManager.dll")));
  var F=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
  var plug=Path.Combine(home,"Plugins");
  // pictures: a wide, a tall and a broken one
  void Pic(string t,int w,int h,string n="picture.png"){ using var i=new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(w,h,new SixLabors.ImageSharp.PixelFormats.Rgba32(200,90,40,255)); using var s=File.Create(Path.Combine(plug,t,n)); i.Save(s,new SixLabors.ImageSharp.Formats.Png.PngEncoder()); }
  var pfi=asm.GetType("SE2POVPluginManager.PluginFinder")!; var addr0=pfi.GetField("Address",F)!; Real=(string)addr0.GetValue(null)!; addr0.SetValue(null,"http://127.0.0.1:9/none");
  // Choose folder: first start without a folder, then the search's answers. The rest of the check uses the folder chosen here.
  Directory.CreateDirectory(Path.Combine(home,"Empty")); var txt=Path.Combine(home,"folder.txt"); File.Delete(txt); plug=Path.GetFullPath(plug);
  var pl=asm.GetType("SE2POVPluginManager.PluginManager")!; var ask=asm.GetType("SE2POVPluginManager.FolderPicker")!.GetField("Ask",F)!; void Forget()=>pl.GetField("_folder",F)!.SetValue(null,null);
  typeof(Design).GetProperty("IsDesignMode",F)!.SetValue(null,true); Forget();
  { var cs=(ContentControl)Activator.CreateInstance(asm.GetType("SE2POVPluginManager.PluginListScreen")!)!; var c0=(Control)cs.Content!; bool Says(string s)=>((Control)cs.Content!).GetLogicalDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&(t.Text??"").Contains(s)); Button B(string n)=>((Control)cs.Content!).GetLogicalDescendants().OfType<Button>().Single(b=>b.Content as string==n);
    int Boxes()=>((Control)cs.Content!).GetLogicalDescendants().OfType<CheckBox>().Count();
    void Pick(Func<string?,string?> f){ bool answered=false; ask.SetValue(null,(Func<string?,string?>)(s=>{try{return f(s);}finally{answered=true;}})); B("Choose folder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Wait(()=>answered); Thread.Sleep(100); Dispatcher.UIThread.RunJobs(); }
    Ok("no folder yet: asks for one, no default",Says("Choose your Plugins folder")&&Boxes()==0&&!B("Apply").IsVisible&&!File.Exists(txt));
    Middle("no folder"); Pick(_=>null); Ok("search cancelled: nothing changes",Says("Choose your Plugins folder")&&!File.Exists(txt)&&B("Choose folder").IsEnabled);
    Pick(_=>throw new Exception("test")); Ok("search fails: says so",Says("could not be opened")&&B("Choose folder").IsEnabled);
    Pick(_=>Path.GetPathRoot(plug)); Ok("a whole drive is refused",Says("whole drive")&&!File.Exists(txt));
    Pick(_=>plug); Ok("folder chosen: shown, saved, plugins listed at once",Says(plug)&&Says("Folder saved.")&&File.ReadAllText(txt).Trim()==plug&&Boxes()==Directory.GetDirectories(plug).Length&&B("Apply").IsEnabled);
    { var again=(ContentControl)Activator.CreateInstance(asm.GetType("SE2POVPluginManager.PluginListScreen")!)!; Ok("help line at the bottom",((Control)again.Content!).GetLogicalDescendants().OfType<TextBlock>().Any(t=>t.Text=="New plugin? Unzip it into its own folder in there, open this window again, tick it and press Apply.")); }
    void Middle(string w){ var c1=(Control)cs.Content!; cs.Content=null; var win=new Window{Width=1920,Height=1080,Content=c1}; win.Show(); Dispatcher.UIThread.RunJobs(); var b=c1.GetVisualDescendants().OfType<Button>().Single(x=>x.Content as string=="Choose folder"); var box=(Control)b.Parent!; var p=box.TranslatePoint(new Point(box.Bounds.Width/2,box.Bounds.Height/2),win)!.Value; Console.WriteLine($"-- block {box.Bounds.Size} middle at {p}"); Ok(w+": block in the middle",Math.Abs(p.X-960)<2&&Math.Abs(p.Y-540)<12&&box.IsEffectivelyVisible); win.Content=null; win.Close(); cs.Content=c1; }
    string? from=null; Pick(s=>{from=s;return Path.GetFullPath(Path.Combine(home,"Empty"));}); Ok("changed: search starts in the old folder, empty one says so",from==plug&&Boxes()==0&&Says("No plugins in this folder yet")); Middle("empty folder");
    var gone=Path.GetFullPath(Path.Combine(home,"Gone")); Pick(_=>gone); Ok("folder gone: says so, not made again",Says("can't be found")&&Says(gone)&&!Directory.Exists(gone)); Middle("folder gone");
    Pick(_=>plug); Forget(); Ok("next game start: same folder",(string?)pl.GetProperty("Folder",F)!.GetValue(null)==plug); }
  var dirs=Directory.GetDirectories(plug).Select(Path.GetFileName).ToList(); Pic(dirs[0]!,1920,1080); Pic(dirs[1]!,300,900);
  File.WriteAllText(Path.Combine(plug,dirs[2]!,"picture.png"),"not a picture");
  var pp=asm.GetType("SE2POVPluginManager.PluginProblems")!; pp.GetMethod("Add",F)!.Invoke(null,new object?[]{dirs[2],"test problem",null});
  typeof(Design).GetProperty("IsDesignMode",F)!.SetValue(null,true);
  { var b=(Button)asm.GetType("SE2POVPluginManager.PluginListScreen")!.GetMethod("MenuButton",F)!.Invoke(null,new object[]{"x"})!; b.Template=new Avalonia.Controls.Templates.FuncControlTemplate<Button>((_,s)=>{var e=new Border{Name="PART_Border",MinHeight=60}; s.Register("PART_Border",e); return e;}); var t=new Window{Width=300,Height=200,Content=b}; t.Show(); Dispatcher.UIThread.RunJobs(); Ok("a button edge that wants 60 fits the lower button",b.GetVisualDescendants().OfType<Border>().First().Bounds.Height==40&&b.Bounds.Height==40); t.Close(); }
  // The text on every line, with a list of our own.
  { object Rd(string j)=>pfi.GetMethod("Read",F)!.Invoke(null,new object[]{j})!; string V(string v,string d,string f)=>$$"""{"version":"{{v}}","date":"{{d}}","files":[{"name":"{{f}}"}]}"""; string P(string n,params string[] v)=>$$"""{"name":"{{n}}","page":"https://github.com/a/{{n}}","versions":[{{string.Join(",",v)}}]}"""; string today=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
    var fake=Rd("{\"plugins\":["+string.Join(",",P("one",V("v1","2025-01-01T00:00:00Z",dirs[0]+".zip"),V("v2",today,"new.zip")),P("two",V("v1","2025-01-01T00:00:00Z",dirs[1]+".zip")),P("same",V("v1","2025-01-01T00:00:00Z",dirs[3]+".zip"),V("v2",today,dirs[3]+".zip")),P("x",V("v1","2025-01-01T00:00:00Z",dirs[5]+".zip")),P("y",V("v1","2025-01-01T00:00:00Z",dirs[5]+".zip")),P("four",V("v1","2025-01-01T00:00:00Z",dirs[2]+".zip"),V("v2",today,"n.zip")))+"]}");
    Wait(()=>pfi.GetField("_waiting",F)!.GetValue(null)==null); pfi.GetField("_list",F)!.SetValue(null,fake); pfi.GetField("_read",F)!.SetValue(null,DateTime.UtcNow);
    ((HashSet<string>)asm.GetType("SE2POVPluginManager.PluginSwitch")!.GetField("Leftovers",F)!.GetValue(null)!).Add(dirs[6]!);
    var c2=(ContentControl)Activator.CreateInstance(asm.GetType("SE2POVPluginManager.PluginListScreen")!)!; var root=(Control)c2.Content!; c2.Content=null; var win=new Window{Width=1920,Height=1080,Content=root}; win.Show(); Dispatcher.UIThread.RunJobs();
    Grid L(int i)=>root.GetVisualDescendants().OfType<CheckBox>().Select(b=>b.Parent).OfType<Grid>().ElementAt(i); string St(int i)=>((TextBlock)L(i).Children[1]).Text??""; TextBlock Wy(int i)=>((DockPanel)((Border)L(i).Children[2]).Child!).Children.OfType<TextBlock>().Single(); string Tip(int i)=>(ToolTip.GetTip(L(i).Children[2]) as TextBlock)?.Text??"";
    for(int i=0;i<6;i++) Console.WriteLine($"-- {dirs[i]}: [{St(i)}] {Wy(i).Text}   (mouse-over: {Tip(i).Replace("\n"," / ")})");
    Ok("update notice, old file only in the mouse-over",St(0)=="Off"&&Wy(0).Text=="Update available: v2. Click to open the author's page."&&Wy(0).TextDecorations!=null&&Tip(0).Contains("Older file"));
    Ok("old file without an update",Wy(1).Text=="Older file, may not work with the current game version."&&Wy(1).TextDecorations==null);
    Ok("failed: why, and click for details; the rest in the mouse-over",St(2)=="Failed"&&Wy(2).Text=="test problem Click for details."&&Tip(2).Contains("what you can do")&&Tip(2).Contains("Update available: v2."));
    Ok("no way to stop itself: Off with a yellow text, not Failed",St(6)=="Off"&&Wy(6).Text=="Turned off. Parts of it may stay on until you quit the game."&&(Wy(6).Foreground as SolidColorBrush)!.Color==Color.FromRgb(255,210,63)&&Wy(6).TextDecorations==null);
    Ok("the same file name in every version: no notice",Wy(3).Text==""&&St(3)=="Off"&&Tip(3)==""); Ok("empty folder says so",Wy(4).Text=="No plugin in this folder."&&St(4)==""); Ok("a name of two plugins: no notice",Wy(5).Text=="");
    Ok("texts under each other, inside the line",Enumerable.Range(0,dirs.Count).All(i=>L(i).Children[1].Bounds.X==620&&L(i).Children[2].Bounds.X==700&&L(i).Children[0].Bounds.Right<=620&&L(i).Children[2].Bounds.Right<=L(i).Bounds.Width+0.5));
    Console.WriteLine($"-- line height {((Control)L(0).Parent!).Bounds.Height}, failed one {((Control)L(2).Parent!).Bounds.Height}");
    win.Content=null; win.Close(); pfi.GetField("_list",F)!.SetValue(null,null); }
  foreach(var (w,h) in new[]{(1920,1080),(2560,1080)}){
  var c=(Control)((ContentControl)Activator.CreateInstance(asm.GetType("SE2POVPluginManager.PluginListScreen")!)!).Content!;
  var parent=c.Parent as ContentControl; parent!.Content=null;

   var win=new Window{Width=w,Height=h,Content=c}; win.Show(); Dispatcher.UIThread.RunJobs();
   var sc=c.GetVisualDescendants().OfType<ScrollViewer>().First(s=>s.IsEffectivelyVisible&&s.Content is Panel q&&q.Children.OfType<StackPanel>().Any()); var wall=((Panel)sc.Content!).Children.OfType<StackPanel>().First(); var cards=wall.Children.ToList();
   Console.WriteLine($"-- {w}x{h}: {cards.Count} cards, wall {wall.Bounds}, scroll view {sc.Viewport}, content {sc.Extent}");
   { var ch=c.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string=="Choose folder"); var row=(Grid)ch.Parent!; Ok("Choose folder row fits",row.Children.All(k=>k.Bounds.Right<=1760&&k.Bounds.Height<=60)&&row.Bounds.Height<=60); Console.WriteLine($"-- folder row {string.Join(" | ",row.Children.Select(k=>k.Bounds))}"); }
   Ok("one card per folder",cards.Count==dirs.Count);
   Ok("one plugin per line",Enumerable.Range(1,cards.Count-1).All(i=>cards[i].Bounds.Y>=cards[i-1].Bounds.Bottom-0.5)); Console.WriteLine($"-- line height {cards[0].Bounds.Height}");
   Ok("wall fits the page width",wall.Bounds.Width<=sc.Viewport.Width);
   Ok("scrolls when there are many",sc.Extent.Height>sc.Viewport.Height);
   var btn=c.GetVisualDescendants().OfType<Button>().Where(b=>b.Content is "Apply" or "Close").ToList();
   Ok("Apply and Close inside the window",btn.Count==2&&btn.All(b=>{var p=b.TranslatePoint(new Point(b.Bounds.Width,b.Bounds.Height),win);return p is {} q&&q.X<=w&&q.Y<=h;}));
   Ok("two pictures, others the folder",c.GetVisualDescendants().OfType<Image>().Count()==2);
   Ok("long name stays in its card",cards.All(k=>k.GetVisualDescendants().OfType<CheckBox>().Single().Bounds.Right<=sc.Viewport.Width));
   var red=cards[2].GetVisualDescendants().OfType<TextBlock>().First(t=>t.Text==dirs[2]); Ok("failed plugin has a red name",(red.Foreground as SolidColorBrush)!.Color==Color.FromRgb(240,72,62));
   var s=c.GetVisualDescendants().OfType<TextBox>().First(); s.Text=dirs[1]!.ToLower(); Dispatcher.UIThread.RunJobs(); Ok("search finds one",cards.Count(x=>x.IsVisible)==1); Ok("nothing grey below a short list",wall.Bounds.Height<=cards[1].Bounds.Height+0.5); s.Text="zzzz"; Dispatcher.UIThread.RunJobs(); Ok("search with no match says so",c.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsEffectivelyVisible&&t.Text=="No plugin with that name.")); s.Text=""; Dispatcher.UIThread.RunJobs(); Ok("empty search shows all",cards.All(x=>x.IsVisible));
   Find(c,win,asm,w,h);
   win.Content=null; win.Close(); }
  Console.WriteLine(bad==0?"ALL PASSED":bad+" FAILED");
 } }
class App:Application{ public override void Initialize(){ Styles.Add(new Avalonia.Themes.Simple.SimpleTheme()); } }
