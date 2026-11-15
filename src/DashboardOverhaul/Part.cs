using ResoniteModLoader;

namespace DashboardOverhaul;

// What each tab overhaul derives from when it is built into DashboardOverhaul instead of as a mod of its own. RML loads
// only one ResoniteMod per DLL, so the five tab overhauls can't each stay a ResoniteMod in here; this gives them the same
// members they use from ResoniteMod (name, version, OnEngineInit, GetConfiguration, logging), so their code is unchanged.
public abstract class Part
{
    public abstract string Name { get; }
    public abstract string Author { get; }
    public abstract string Version { get; }
    public virtual string? Link => null;

    public virtual void OnEngineInit()
    {
    }

    // Every part shares DashboardOverhaul's configuration; each part's setting names start with its own prefix.
    protected ModConfiguration? GetConfiguration() => DashboardOverhaul.Instance?.GetConfiguration();

    protected static void Msg(object message) => ResoniteMod.Msg(message);
    protected static void Warn(object message) => ResoniteMod.Warn(message);
    protected static void Error(object message) => ResoniteMod.Error(message);
}
