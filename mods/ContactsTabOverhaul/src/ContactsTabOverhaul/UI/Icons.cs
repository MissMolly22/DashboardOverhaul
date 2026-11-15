using System;
using System.IO;
using System.Threading.Tasks;
using FrooxEngine;
using FrooxEngine.Store;
using ResoniteModLoader;

namespace ContactsTabOverhaul;

// The icons the mod uses that aren't in the game's OfficialAssets class.
//
// ProfileBust and Clipboard are from Resonite's own white icon set (DefaultProfileImage_Transparent and Paste);
// resdb:/// addresses are Resonite's public asset store, so they load for everyone.
//
// The icon set has no thumbtack (its "Pin" icons are map pins), so the mod carries its own image (Assets/
// Thumbtack.png, embedded in the DLL). The Contacts screen lives in userspace, which only exists on this machine, so
// the image doesn't need uploading: it's written to a temp file and imported into the local asset database, the
// same way the game imports a dropped image, giving a local:// address.
internal static class Icons
{
    public static readonly Uri ProfileBust = new("resdb:///071d97ffadf6446178ee309f8f1f8993625e4fc587c97e112e21cb0ea35fae4b.png");
    public static readonly Uri Clipboard = new("resdb:///7e5a0f8d6e644076aa49beaec62d48a198b4ad772fd765f2b4c972550c0aa9af.png");

    private static Task<Uri?>? _thumbtack;

    // The thumbtack's local:// address once imported, or null until then (or if the import failed).
    public static Uri? Thumbtack => _thumbtack is { IsCompletedSuccessfully: true } done ? done.Result : null;

    // Starts the import (once per session). `ready` runs when the address becomes available.
    public static void LoadThumbtack(Engine engine, Action ready)
    {
        _thumbtack ??= ImportThumbtack(engine);
        if (!_thumbtack.IsCompleted) _thumbtack.ContinueWith(_ => ready(), TaskScheduler.Default);
    }

    private static async Task<Uri?> ImportThumbtack(Engine engine)
    {
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "ContactsTabOverhaul-Thumbtack.png");
            using (var resource = typeof(Icons).Assembly.GetManifestResourceStream("ContactsTabOverhaul.Assets.Thumbtack.png")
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
