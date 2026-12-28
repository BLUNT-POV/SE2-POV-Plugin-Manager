// A plugin that does nothing, in two versions: for the check of updating.
public class Tiny : Keen.VRage.Core.Plugins.IPlugin, System.IDisposable { public Tiny(Keen.VRage.Core.Plugins.PluginHost host) { } public void Dispose() { }
#if V1
 public const int V = 1;
#else
 public const int V = 2;
#endif
}
