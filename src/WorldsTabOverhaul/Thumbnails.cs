using System;
using System.IO;
using System.Threading.Tasks;
using FrooxEngine.Store;
using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using SkyFrost.Base;
using Record = FrooxEngine.Store.Record;

namespace WorldsTabOverhaul;

// Adds to each world thumbnail in the dash:
//  - "Public" (anyone can open it) and "Published" (also listed in the Published Worlds tab) tags on your own worlds;
//  - a heart on public worlds that adds them to Favorite Worlds (pink when favourited).
// Only thumbnails in the dash (userspace) are touched, and every slot added here is non-persistent.
internal static class Thumbnails
{
    private const string PublicSlotName = "PublishedWorldMark";
    private const string PublishedSlotName = "PublishedWorldMark.Listed";
    private const string HeartSlotName = "WorldsTabOverhaul.Heart";
    private static readonly colorX Green = new(0.15f, 0.55f, 0.25f, 0.9f);
    private static readonly colorX Gold = new(0.7f, 0.5f, 0.1f, 0.9f);
    private static readonly colorX HeartBackdrop = new(0f, 0f, 0f, 0.55f);
    private static readonly colorX HeartOff = new(1f, 1f, 1f, 0.8f);
    internal static readonly colorX Pink = new(1f, 0.4f, 0.7f, 1f);

    // UpdateInfo runs whenever a thumbnail is pointed at a world or that world's record/sessions change, so this keeps
    // the tags and heart in step with the record without polling.
    public static void AfterUpdateInfo(LegacyWorldThumbnailItem __instance, Record record)
    {
        if (__instance.World != Userspace.UserspaceWorld || !ModState.Active) return;
        Guard.Run("a world thumbnail", () => Update(__instance, record));
    }

    // Re-runs the update on every thumbnail in the dash, after a setting changes or the mod is switched back on.
    public static void RefreshAll()
    {
        if (!ModState.Active) return;
        foreach (var item in ModState.InDash<LegacyWorldThumbnailItem>()) Update(item, item.CachedRecord);
    }

    // Takes the tags, hearts and person icon back off every thumbnail in the dash.
    public static void RemoveAll()
    {
        foreach (var item in ModState.InDash<LegacyWorldThumbnailItem>())
        {
            var subHeader = item._detailRoot.Target?.Slot.Parent;
            subHeader?.FindChild(PublicSlotName)?.Destroy();
            subHeader?.Parent?.FindChild(PublishedSlotName)?.Destroy();
            subHeader?.Parent?.FindChild(HeartSlotName)?.Destroy();

            var counter = item._counterText.Target;
            string content = counter?.Content.Value ?? "";
            string restored = content
                .Replace("<sprite name=" + GreenBustSprite + ">", EngineIcon)
                .Replace("<sprite name=" + BustSprite + ">", EngineIcon);
            if (counter != null && restored != content) counter.Content.Value = restored;
        }
    }

    private static void Update(LegacyWorldThumbnailItem item, Record? record)
    {
        // The detail label sits in the left 70% of the "SubHeader" strip under the name; the Public tag takes the
        // right end of that strip and the Published tag sits directly below it.
        var subHeader = item._detailRoot.Target?.Slot.Parent;
        var content = subHeader?.Parent;
        if (subHeader == null || content == null) return;

        bool valid = record != null && !record.IsDeleted;   // machine-local worlds have no record and get nothing

        // Public: anyone can open it (a link works). Published: also listed, so it shows in the Published Worlds tab.
        // The world publisher sets both; making a world public by editing it leaves it unlisted unless it was
        // submitted somewhere.
        bool isPublic = valid && TagsInScope(item, record!) && record!.IsPublic;
        bool isPublished = isPublic && record!.IsListed;

        SetPart(subHeader, PublicSlotName, isPublic, slot =>
            BuildTag(item.World, slot, Green, "<sprite name=" + nameof(SessionAccessLevel.Anyone) + ">Public")
                .SetProportionalRight(0.27f));
        SetPart(content, PublishedSlotName, isPublished, slot =>
        {
            // SubHeader spans 0.700-0.825 of the content height; this is the same-sized strip just below it.
            var rect = BuildTag(item.World, slot, Gold, "Published");
            rect.AnchorMin.Value = new float2(0.73f, 0.575f);
            rect.AnchorMax.Value = new float2(1f, 0.7f);
        });

        // A world that stops being public keeps its heart while it's a favourite, so it can still be removed.
        // Favourites belong to an account, so there are no hearts while logged out.
        bool favourite = valid && Favorites.Contains(item.Engine, record!);
        bool heart = valid && WorldsTabOverhaul.Get(WorldsTabOverhaul.ShowHearts) && Favorites.Available(item.Engine)
                     && (record!.IsPublic || favourite);
        var heartSlot = SetPart(content, HeartSlotName, heart, slot => BuildHeart(item, slot));
        if (heart) SetHeartColor(heartSlot!, favourite);

        UseBustForPeopleCount(item);
    }

    // The engine's user counter uses the Contacts tab's envelope icon; swap it for a green person bust. Sprites in
    // text ignore colour tags, so the mod carries a green copy of Resonite's white bust (Assets/GreenBust.png) and
    // imports it into the local asset database; the white bust is shown until that import has finished.
    private const string EngineIcon = "<sprite name=people>";
    private const string BustSprite = "wto_bust";
    private const string GreenBustSprite = "wto_bust_green";
    private static readonly Uri Bust = new("resdb:///071d97ffadf6446178ee309f8f1f8993625e4fc587c97e112e21cb0ea35fae4b.png");
    private static World? _bustAddedTo;
    private static World? _greenBustAddedTo;
    private static Task<Uri?>? _greenBust;

    private static void UseBustForPeopleCount(LegacyWorldThumbnailItem item)
    {
        var counter = item._counterText.Target;
        if (counter == null) return;
        string content = counter.Content.Value ?? "";

        string whiteIcon = "<sprite name=" + BustSprite + ">";
        if (!content.Contains(EngineIcon) && !content.Contains(whiteIcon)) return;

        _greenBust ??= ImportGreenBust(item.Engine);
        var green = _greenBust is { IsCompletedSuccessfully: true } done ? done.Result : null;
        if (green != null && _greenBustAddedTo != item.World)
        {
            AddSprite(item.World, GreenBustSprite, green);
            _greenBustAddedTo = item.World;
        }
        else if (green == null && _bustAddedTo != item.World)
        {
            AddSprite(item.World, BustSprite, Bust);
            _bustAddedTo = item.World;
        }

        string icon = green != null ? "<sprite name=" + GreenBustSprite + ">" : whiteIcon;
        string updated = content.Replace(EngineIcon, icon).Replace(whiteIcon, icon);
        if (updated != content) counter.Content.Value = updated;
    }

    // The icon font is shared by every thumbnail in this world, so each sprite is added once.
    private static void AddSprite(World world, string name, Uri url)
    {
        foreach (var fontSet in LegacyWorldItem.GetWorldIconFontCollection(world).FontSets)
            if (fontSet is DynamicSpriteFont sprites)
            {
                sprites.AddSprite(name, url, 1.25f);
                return;
            }
    }

    // The dash lives in userspace, which only exists on this machine, so the image doesn't need uploading: it's
    // written to a temp file and imported like a dropped image, giving a local:// address.
    private static async Task<Uri?> ImportGreenBust(Engine engine)
    {
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "WorldsTabOverhaul-GreenBust.png");
            using (var resource = typeof(Thumbnails).Assembly.GetManifestResourceStream("WorldsTabOverhaul.Assets.GreenBust.png")
                                  ?? throw new FileNotFoundException("Embedded GreenBust.png is missing."))
            using (var file = File.Create(path))
            {
                await resource.CopyToAsync(file);
            }
            return await engine.LocalDB.ImportLocalAssetAsync(path, LocalDB.ImportLocation.Copy);
        }
        catch (Exception ex)
        {
            ResoniteModLoader.ResoniteMod.Warn("Could not load the green people icon; using the white one. " + ex.Message);
            return null;
        }
    }

    private static Slot? SetPart(Slot parent, string name, bool show, Action<Slot> build)
    {
        var part = parent.FindChild(name);
        if (!show)
        {
            if (part != null && part.ActiveSelf) part.ActiveSelf = false;
            return part;
        }
        if (part == null)
        {
            part = parent.AddSlot(name, persistent: false);
            build(part);
        }
        if (!part.ActiveSelf) part.ActiveSelf = true;
        return part;
    }

    // Tags go on your worlds only: ones you own, or ones of a group you can edit (manage) worlds for. The "own worlds"
    // list filter alone isn't enough: the Group Worlds list sets it too, and lists every world of your groups.
    // With only_my_worlds, they're also limited to the My Created Worlds list.
    private static bool TagsInScope(LegacyWorldThumbnailItem item, Record record)
    {
        if (!WorldsTabOverhaul.Get(WorldsTabOverhaul.ShowTags)) return false;
        if (!IsYours(item, record)) return false;
        if (!WorldsTabOverhaul.Get(WorldsTabOverhaul.OnlyMyWorlds)) return true;
        var manager = item.Slot.GetComponentInParents<LegacyWorldListManager>();
        // My Created Worlds is the own-worlds list filtered to you as owner; Group Worlds has no owner filter.
        return manager != null && manager.OwnWorlds.Value && !string.IsNullOrEmpty(manager.ByOwner.Value);
    }

    private static bool IsYours(LegacyWorldThumbnailItem item, Record record)
    {
        string? ownerId = record.OwnerId;
        if (string.IsNullOrEmpty(ownerId)) return false;
        if (ownerId == item.Cloud.CurrentUserID) return true;
        return IdUtil.GetOwnerType(ownerId) == OwnerType.Group && item.Engine.RecordManager.CanModify(ownerId);
    }

    // Styled like the thumbnail's own labels (rounded button sprite, the world icon font).
    private static RectTransform BuildTag(World world, Slot slot, colorX tint, string label)
    {
        var rect = slot.AttachComponent<RectTransform>();

        var image = slot.AttachComponent<Image>();
        image.Tint.Value = tint;
        image.Sprite.Target = RadiantUI_Constants.GetButtonSprite(world);
        image.NineSliceSizing.Value = NineSliceSizing.RectHeight;
        image.InteractionTarget.Value = false;

        var content = slot.AddSlot("Content").AttachComponent<RectTransform>();
        content.AddProportionalPadding(0.05f);
        var text = content.Slot.AttachComponent<Text>();
        text.Font.Target = LegacyWorldItem.GetWorldIconFontCollection(world);
        text.Content.Value = label;
        text.AutoSize = true;
        text.AutoSizeMin.Value = 0f;
        text.Color.Value = colorX.White;
        text.VerticalAlign.Value = TextVerticalAlignment.Middle;
        text.HorizontalAlign.Value = TextHorizontalAlignment.Center;
        return rect;
    }

    // A small square at the left, just below the host / author line (SubHeader, 0.700-0.825 of the height).
    private static void BuildHeart(LegacyWorldThumbnailItem item, Slot slot)
    {
        var rect = slot.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = new float2(0.01f, 0.53f);
        rect.AnchorMax.Value = new float2(0.10f, 0.685f);

        var backdrop = slot.AttachComponent<Image>();
        backdrop.Tint.Value = HeartBackdrop;
        backdrop.Sprite.Target = RadiantUI_Constants.GetButtonSprite(item.World);
        backdrop.NineSliceSizing.Value = NineSliceSizing.RectHeight;

        var button = slot.AttachComponent<Button>();
        ButtonTint.UseBaseColor(button, HeartBackdrop);
        button.LocalPressed += (_, _) => Guard.Try("favouriting a world", () =>
        {
            // The tile is reused for other worlds, so read its current record at press time.
            var record = item.CachedRecord;
            if (record == null || record.IsDeleted) return;
            SetHeartColor(slot, Favorites.Toggle(item.Engine, record));
        });

        var icon = slot.AddSlot("Icon").AttachComponent<RectTransform>();
        icon.AddProportionalPadding(0.18f);
        var image = icon.Slot.AttachComponent<Image>();
        image.Sprite.Target = icon.Slot.AttachSprite(OfficialAssets.Common.Icons.Heart);
        image.PreserveAspect.Value = true;
        image.InteractionTarget.Value = false;
        image.Tint.Value = HeartOff;
    }

    private static void SetHeartColor(Slot heart, bool favourite)
    {
        var image = heart.FindChild("Icon")?.GetComponent<Image>();
        if (image == null) return;
        var color = favourite ? Pink : HeartOff;
        if (image.Tint.Value != color) image.Tint.Value = color;
    }
}
