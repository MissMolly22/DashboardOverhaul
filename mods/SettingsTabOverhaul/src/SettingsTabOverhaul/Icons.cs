using System;
using System.IO;
using System.Threading.Tasks;
using FrooxEngine;
using FrooxEngine.Store;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// The pin buttons' thumbtack. Resonite's icon set has no thumbtack (its "Pin" icons are map pins), so the mod carries
// its own image (Assets/Thumbtack.png, embedded in the DLL; the same one ContactsTabOverhaul uses). The Settings screen
// lives in userspace, which only exists on this machine, so the image doesn't need uploading: it's written to a temp
// file and imported into the local asset database, the way the game imports a dropped image, giving a local://
// address. The map pin stands in until then (or if the import fails).
internal static class Icons
{
    public static readonly Uri Fallback = OfficialAssets.Common.Icons.Pin;

    private static Task<Uri?>? _thumbtack;

    public static Uri Thumbtack => _thumbtack is { IsCompletedSuccessfully: true, Result: { } uri } ? uri : Fallback;

    // Starts the import (once per session). `ready` runs (on a background thread) when the thumbtack is available.
    public static void LoadThumbtack(Engine engine, Action ready)
    {
        _thumbtack ??= ImportThumbtack(engine);
        if (!_thumbtack.IsCompleted) _thumbtack.ContinueWith(_ => ready(), TaskScheduler.Default);
    }

    private static async Task<Uri?> ImportThumbtack(Engine engine)
    {
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "SettingsTabOverhaul-Thumbtack.png");
            using (var resource = typeof(Icons).Assembly.GetManifestResourceStream("SettingsTabOverhaul.Assets.Thumbtack.png")
                                  ?? throw new FileNotFoundException("Embedded Thumbtack.png is missing."))
            using (var file = File.Create(path))
            {
                await resource.CopyToAsync(file);
            }
            return await engine.LocalDB.ImportLocalAssetAsync(path, LocalDB.ImportLocation.Copy);
        }
        catch (Exception ex)
        {
            ResoniteMod.Warn("Could not load the thumbtack icon; using the map pin instead. " + ex.Message);
            return null;
        }
    }
}
