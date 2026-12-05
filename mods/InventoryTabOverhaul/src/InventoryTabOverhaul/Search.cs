using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;
using Record = FrooxEngine.Store.Record;

namespace InventoryTabOverhaul;

internal enum Scope { ThisFolder, Subfolders, Everywhere }

// Searching by name, with optional type filters, in one of three scopes:
//
//   This folder     tiles in the open folder that don't match are hidden. Instant; type filters alone work here too
//                   ("show only avatars").
//   Subfolders too  the open folder and every folder inside it,
//   Everywhere      the whole inventory you're in (yours or a group's):
//                   folders are loaded as needed (from this computer's cache when possible, otherwise one cloud request
//                   per folder, two at a time) and the matches are shown as a results view. Folders already loaded
//                   this session cost nothing, so the second search is instant.
//
// Shared (link) folders are never searched or followed: they belong to other people, can lead anywhere (including back
// into each other), and would make "Everywhere" unbounded.
//
// The results view is a stand-in folder (RecordDirectory's list constructor, the one the logged-out view uses) holding
// the matching items, plus the matching folders added afterwards. They're added directly rather than through the
// constructor because that constructor makes every folder it's given a child of itself, which would cut real folders
// off from their parents. So result tiles behave like normal ones: double-click spawns an item or opens a folder (at its
// real place, with its real path).
//
// Opening any folder clears the search text and goes back to "This folder"; type filters stay on.
internal sealed class Search(InventoryBrowser browser)
{
    public const int MaxResults = 400;
    private const double TypingDelay = 0.35;
    private const int ParallelLoads = 2;   // gentle on the cloud; the game's client also retries busy/failed requests

    public static readonly IReadOnlyList<(string Label, Kind? Kind)> Chips =
    [
        ("Folders", null), ("Avatars", Kind.Avatar), ("Worlds", Kind.World), ("Facets", Kind.Facet), ("Tools", Kind.Tool),
        ("Gadgets", Kind.Gadget), ("Photos", Kind.Photo), ("Textures", Kind.Texture), ("Audio", Kind.Audio),
        ("Video", Kind.Video), ("Other", Kind.Other),
    ];

    private readonly HashSet<string> _filters = [];
    private Dictionary<Record, RecordDirectory> _sources = [];   // the real folder each result item is in
    private int _generation;
    private double _typedAt = -1;
    private bool _opening;
    private int _checked;
    private bool _crawling;

    public string Query { get; private set; } = "";
    public Scope Scope { get; private set; } = Scope.ThisFolder;
    public IReadOnlyCollection<string> Filters => _filters;
    public string Status { get; private set; } = "";
    public int ResultCount { get; private set; }

    // The stand-in folder currently showing results (null when not showing any), and where to go back to.
    public RecordDirectory? ResultsDir { get; private set; }
    public RecordDirectory? ReturnDir { get; private set; }

    // Set whenever anything shown in the search box changed; the box clears it after refreshing.
    public bool Dirty { get; set; } = true;

    public bool Active => Query.Trim().Length > 0 || _filters.Count > 0;
    public bool Wide => Scope != Scope.ThisFolder && Active;
    public bool ShowingResults => ResultsDir != null && browser.CurrentDirectory == ResultsDir;

    // ---- input ---------------------------------------------------------------------------------------------------

    public void SetQuery(string text)
    {
        if (text == Query) return;
        Query = text;
        _typedAt = browser.Time.WorldTime;   // searched once typing pauses (Tick)
        Dirty = true;
    }

    // Enter in the text box: search now rather than waiting for the typing pause.
    public void Commit()
    {
        if (_typedAt >= 0) Run();
    }

    public void SetScope(Scope scope)
    {
        if (scope == Scope) return;
        Scope = scope;
        Run();
    }

    public void ToggleFilter(string label)
    {
        if (!_filters.Remove(label)) _filters.Add(label);
        Run();
    }

    public void ClearFilters()
    {
        if (_filters.Count == 0) return;
        _filters.Clear();
        Run();
    }

    // Ends the search entirely (the ✕ in the path bar): back to the folder you were in, everything shown.
    public void Close()
    {
        Query = "";
        _filters.Clear();
        Scope = Scope.ThisFolder;
        Run();
    }

    public void Tick()
    {
        if (_typedAt >= 0 && browser.Time.WorldTime - _typedAt >= TypingDelay)
        {
            _typedAt = -1;
            Run();
        }
        if (_crawling)
        {
            Status = $"Searching… {Volatile.Read(ref _checked)} folders checked";
            Dirty = true;
        }
    }

    // Called when the browser opens a folder.
    public void OnNavigated(RecordDirectory? directory)
    {
        if (_opening || directory == ResultsDir || directory == browser.CurrentDirectory) return;
        Interlocked.Increment(ref _generation);   // drop any search still running
        _crawling = false;
        ResultsDir = null;
        if (Query.Length > 0 || Scope != Scope.ThisFolder)
        {
            Query = "";
            Scope = Scope.ThisFolder;
        }
        Status = "";
        Dirty = true;
    }

    // ---- running -------------------------------------------------------------------------------------------------

    public void Run()
    {
        Dirty = true;
        _typedAt = -1;
        int generation = Interlocked.Increment(ref _generation);
        _crawling = false;

        if (!Wide)
        {
            if (ShowingResults && ReturnDir != null) OpenInternal(ReturnDir);
            ResultsDir = null;
            ApplyHere();
            return;
        }

        var here = ShowingResults ? ReturnDir : browser.CurrentDirectory;
        if (here == null || here == ResultsDir)
        {
            Status = here == null ? "Open an inventory to search it" : "";
            return;
        }
        ReturnDir = here;
        var start = Scope == Scope.Everywhere ? here.GetRootDirectory() : here;
        var terms = Terms(Query);
        var filters = _filters.ToHashSet();
        _checked = 0;
        _crawling = true;
        Status = "Searching…";

        Task.Run(async () =>
        {
            try
            {
                var directories = await Crawl(start, generation);
                if (!IsCurrent(generation)) return;
                var (folders, items, sources, total) = Match(start, directories, terms, filters);
                browser.RunSynchronously(() => Guard.Run("showing search results", () =>
                {
                    if (!IsCurrent(generation) || browser.IsRemoved) return;
                    _crawling = false;
                    _sources = sources;
                    ShowResults(folders, items, total);
                }));
            }
            catch (Exception ex)
            {
                ResoniteMod.Warn("Search failed: " + ex.Message);
                browser.RunSynchronously(() =>
                {
                    if (!IsCurrent(generation) || browser.IsRemoved) return;
                    _crawling = false;
                    Status = "Search failed (see log)";
                    Dirty = true;
                });
            }
        });
    }

    // The background search checks this between steps: a newer search (or opening a folder) makes it stop.
    private bool IsCurrent(int generation) => Volatile.Read(ref _generation) == generation;

    // Every folder under (and including) `start`, loading them level by level, a few at a time. Links are skipped.
    private async Task<List<RecordDirectory>> Crawl(RecordDirectory start, int generation)
    {
        var all = new List<RecordDirectory>();
        var level = new List<RecordDirectory> { start };
        using var gate = new SemaphoreSlim(ParallelLoads);
        while (level.Count > 0 && IsCurrent(generation))
        {
            await Task.WhenAll(level.Select(async directory =>
            {
                await gate.WaitAsync();
                try { if (IsCurrent(generation)) await Load(directory); }   // a newer search started: stop loading
                finally { gate.Release(); }
                Interlocked.Increment(ref _checked);
            }));
            all.AddRange(level);
            level = level.SelectMany(d => Snapshot(d.Subdirectories)).Where(d => !d.IsLink).ToList();
        }
        return all;
    }

    // From this computer's cache if it has the folder, otherwise from the cloud. Either way the game keeps it loaded
    // for the rest of the session.
    private static async Task Load(RecordDirectory directory)
    {
        if (directory.CurrentLoadState != RecordDirectory.LoadState.NotLoaded) return;
        try
        {
            if (!await directory.TryLocalCacheLoad()) await directory.EnsureFullyLoaded();
        }
        catch (Exception ex)
        {
            ResoniteMod.Debug($"Search could not load {directory.Path}: {ex.Message}");
        }
    }

    // The game fills these lists on background threads; copying can collide with a write, so try a few times.
    private static T[] Snapshot<T>(IReadOnlyList<T> list)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return list.ToArray(); }
            catch (Exception) when (attempt < 3) { }
        }
    }

    private static (List<RecordDirectory> Folders, List<Record> Items, Dictionary<Record, RecordDirectory> Sources, int Total)
        Match(RecordDirectory start, List<RecordDirectory> directories, string[] terms, HashSet<string> filters)
    {
        var folders = new List<RecordDirectory>();
        var items = new List<Record>();
        var sources = new Dictionary<Record, RecordDirectory>();
        int total = 0;
        foreach (var directory in directories)
        {
            if (directory != start && FolderPasses(directory.Name, terms, filters))
            {
                total++;
                if (folders.Count + items.Count < MaxResults) folders.Add(directory);
            }
            foreach (var record in Snapshot(directory.Records))
            {
                if (!ItemPasses(record, terms, filters)) continue;
                total++;
                if (folders.Count + items.Count < MaxResults)
                {
                    items.Add(record);
                    sources[record] = directory;
                }
            }
        }
        return (folders, items, sources, total);
    }

    private void ShowResults(List<RecordDirectory> folders, List<Record> items, int total)
    {
        var results = new RecordDirectory(browser.Engine, null!, items);
        results.subdirectories.AddRange(folders);   // see the note at the top: no reparenting
        ResultsDir = results;
        ResultCount = total;
        Status = total == 0 ? "No matches" : total > MaxResults ? $"{total} found (first {MaxResults} shown)" : $"{total} found";
        Dirty = true;
        OpenInternal(results);
    }

    // The real folder a result item is in (the results view only lists it), or null if it isn't a result.
    public RecordDirectory? SourceOf(Record record) => _sources.GetValueOrDefault(record);

    // Things moved out of the results (dragged to another folder): they leave the results view.
    public void Forget(IReadOnlyCollection<object> entries)
    {
        if (ResultsDir == null || entries.Count == 0) return;
        int removed = 0;
        foreach (var entry in entries)
        {
            if (entry is Record record && ResultsDir.records.Remove(record))
            {
                _sources.Remove(record);
                removed++;
            }
            else if (entry is RecordDirectory folder && ResultsDir.subdirectories.Remove(folder)) removed++;
        }
        if (removed == 0) return;
        ResultCount = Math.Max(0, ResultCount - removed);
        Status = ResultCount == 0 ? "No matches" : $"{ResultCount} found";
        Dirty = true;
        if (ShowingResults) OpenInternal(ResultsDir);
    }

    private void OpenInternal(RecordDirectory directory)
    {
        _opening = true;
        try { browser.Open(directory, SlideSwapRegion.Slide.None); }
        finally { _opening = false; }
    }

    // "This folder": hide the tiles that don't match. Also run after the game redraws the folder.
    public void ApplyHere()
    {
        if (ShowingResults) return;
        var terms = Terms(Query);
        int shown = 0, total = 0;
        foreach (var grid in new[] { browser._folderGrid.Target, browser._itemGrid.Target })
        {
            if (grid == null || grid.IsRemoved) continue;
            foreach (var slot in grid.Slot.Children)
            {
                var tile = slot.GetComponent<InventoryItemUI>();
                if (tile == null) continue;   // the Back button
                bool visible = !Active || (tile.Item != null
                    ? ItemPasses(tile.Item, terms, _filters)
                    : tile.Directory != null && FolderPasses(tile.Directory.Name, terms, _filters));
                if (slot.ActiveSelf != visible) slot.ActiveSelf = visible;
                total++;
                if (visible) shown++;
            }
        }
        string status = Active ? (shown == 0 ? "No matches in this folder" : $"{shown} of {total} shown") : "";
        if (status != Status)
        {
            Status = status;
            Dirty = true;
        }
    }

    // ---- matching ------------------------------------------------------------------------------------------------

    private static string[] Terms(string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // Every word of the search appears in the name (any order, any case, rich-text tags ignored).
    private static bool NameMatches(string? name, string[] terms)
    {
        if (terms.Length == 0) return true;
        string raw = Sorter.RawName(name);
        foreach (var term in terms)
            if (raw.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) return false;
        return true;
    }

    private static bool FolderPasses(string name, string[] terms, IReadOnlyCollection<string> filters) =>
        (filters.Count == 0 || filters.Contains("Folders")) && NameMatches(name, terms);

    private static bool ItemPasses(Record record, string[] terms, IReadOnlyCollection<string> filters)
    {
        if (filters.Count > 0)
        {
            var kind = Kinds.Of(record);
            bool any = false;
            foreach (var (label, chipKind) in Chips)
                if (chipKind == kind && filters.Contains(label)) { any = true; break; }
            if (!any) return false;
        }
        return NameMatches(record.Name, terms);
    }
}
