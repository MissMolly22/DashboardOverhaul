using System.Collections.Generic;
using Record = FrooxEngine.Store.Record;
using SkyFrost.Base;

namespace InventoryTabOverhaul;

// What sort of thing a saved item is, from the tags the game puts on it when saving. Used by the Types sort (in this
// order) and, later, the search filters.
internal enum Kind { Avatar, World, Facet, Tool, Gadget, Photo, Texture, Audio, Video, Other }

internal static class Kinds
{
    private static readonly HashSet<string> PhotoTags = [RecordTags.Photo, RecordTags.VRPhoto, RecordTags.Photo360, RecordTags.PhotoStereo];
    private static readonly HashSet<string> AudioTags = [RecordTags.AudioClip, RecordTags.AudioPlayer, RecordTags.AudioStreamInterface];
    private static readonly HashSet<string> VideoTags = [RecordTags.VideoClip, RecordTags.VideoPlayer, RecordTags.VideoStream];
    // The game's built-in helper objects: keyboard, camera, displays, progress bars, colour picker, nameplates.
    private static readonly HashSet<string> GadgetTags =
    [
        RecordTags.VirtualKeyboard, RecordTags.InteractiveCamera, RecordTags.TextDisplay, RecordTags.UrlDisplay,
        RecordTags.DocumentDisplay, RecordTags.ProgressBar, RecordTags.WorldLoadingProgress, RecordTags.ColorDialog,
        RecordTags.NameplateTemplate, RecordTags.NoticeDisplay,
    ];

    public static Kind Of(Record record)
    {
        var tags = record.Tags;
        if (tags == null || tags.Count == 0) return Kind.Other;
        if (tags.Contains(RecordTags.CommonAvatar)) return Kind.Avatar;
        if (tags.Contains(RecordTags.WorldOrb)) return Kind.World;
        if (tags.Contains(RecordTags.Facet)) return Kind.Facet;
        if (tags.Contains(RecordTags.CommonTool)) return Kind.Tool;
        if (tags.Overlaps(GadgetTags)) return Kind.Gadget;
        if (tags.Overlaps(PhotoTags)) return Kind.Photo;
        if (tags.Overlaps(AudioTags)) return Kind.Audio;
        if (tags.Overlaps(VideoTags)) return Kind.Video;
        foreach (var tag in tags)
            if (tag.StartsWith("texture_asset:")) return Kind.Texture;
        return Kind.Other;
    }

    public static string Name(Kind kind) => kind switch
    {
        Kind.Gadget => "Gadget",
        _ => kind.ToString(),
    };
}
