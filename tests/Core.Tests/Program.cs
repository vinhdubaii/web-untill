using WebUntill;

var failures = 0;
void Check(bool ok, string name)
{
    if (ok) return;
    failures++;
    Console.WriteLine("FAIL " + name);
}

// Stage Manager
var m = new StageModel();
m.Add(1);
m.Add(2);
Check(m.Stages.Count == 2 && m.IsVisible(2) && !m.IsVisible(1), "new window gets its own stage");
m.Focus(1);
Check(m.IsVisible(1) && !m.IsVisible(2) && m.Focused == 1, "focus switches stage");
m.Add(3, opener: 1);
Check(m.StageOf(3) == m.StageOf(1) && m.IsVisible(1) && m.IsVisible(3), "popup joins opener");
m.Minimize(3);
Check(m.IsMinimized(3) && !m.IsVisible(3) && m.Minimized.SequenceEqual(new[] { 3 }), "minimize");
m.Restore(3);
Check(m.StageOf(3) == m.StageOf(1) && m.Focused == 3, "restore returns to its stage");
m.Detach(3);
Check(m.Stages.Count == 3 && !m.IsVisible(1) && m.IsVisible(3), "detach");
m.Merge(m.StageOf(2)!.Id);
Check(m.Stages.Count == 2 && m.IsVisible(2) && m.IsVisible(3), "merge");
m.Activate(m.StageOf(1)!.Id);
m.Minimize(1);
Check(m.Active is null && !m.Visible.Any() && m.Focused is null, "empty stage shows desktop");
m.Restore(1);
Check(m.IsVisible(1) && m.Stages.Count == 2, "restore after stage was removed");
m.Enabled = false;
Check(m.Visible.Count() == 3 && !m.Inactive.Any(), "stage manager off shows all");
m.Close(1);
m.Close(2);
m.Close(3);
Check(m.Stages.Count == 0 && !m.Visible.Any(), "close all");

// URLs
Check(UrlInput.Normalize("youtube.com") == "https://youtube.com/", "add https");
Check(UrlInput.Normalize(" http://example.com/a ") == "http://example.com/a", "keep http");
Check(UrlInput.Normalize("localhost:3000") == "http://localhost:3000/", "localhost");
Check(UrlInput.Normalize("file:///c:/x") is null, "reject file");
Check(UrlInput.Normalize("javascript:alert(1)") is null, "reject javascript");
Check(UrlInput.Normalize("hello world") is null, "reject spaces");
Check(UrlInput.Normalize("hello") is null, "reject bare word");
Check(UrlInput.DefaultName("https://www.youtube.com/") == "Youtube", "default name");

// Bounds
var b = new Bounds(5000, -50, 10, 10).Clamp(1920, 1080);
Check(b == new Bounds(1840, 0, 360, 240), "clamp off screen");

// Settings
var dir = Directory.CreateTempSubdirectory().FullName;
var store = new SettingsStore(Path.Combine(dir, "settings.json"));
Check(store.Load().Apps.Count == 2, "defaults");
var s = store.Load();
s.Apps[0].LastBounds = new Bounds(1, 2, 500, 400);
s.StageManager = false;
store.Save(s);
store.Save(s);
var loaded = store.Load();
Check(!loaded.StageManager && loaded.Apps[0].LastBounds == new Bounds(1, 2, 500, 400)
      && loaded.Apps[0].Id == s.Apps[0].Id, "round trip");
File.WriteAllText(Path.Combine(dir, "settings.json"), "{broken");
Check(store.Load().Apps.Count == 2 && File.Exists(Path.Combine(dir, "settings.json.bad")), "corrupt file kept");
Directory.Delete(dir, true);

// Pins: the Launchpad holds every site, the Dock only the pinned ones
var pins = Settings.CreateDefault();
Check(pins.PinnedApps().SequenceEqual(pins.Apps), "default sites start pinned");
var added = new WebApp { Name = "New" };
pins.Apps.Add(added);
Check(!pins.IsPinned(added) && pins.PinnedApps().Count == 2, "a new site is not pinned");
pins.Pin(added);
pins.Pin(added);
Check(pins.DockApps!.Count == 3 && pins.PinnedApps()[2] == added, "pin goes to the end, once");
pins.MovePinned(added, -1);
Check(pins.PinnedApps()[1] == added && pins.Apps[2] == added, "moving in the Dock keeps the Launchpad order");
pins.MovePinned(added, 5);
Check(pins.PinnedApps()[1] == added, "move out of range does nothing");
pins.Unpin(added);
Check(!pins.IsPinned(added) && pins.Apps.Contains(added), "unpin keeps the site");
var old = System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Apps":[{"Id":"a"},{"Id":"b"}]}""")!.Normalize();
Check(old.DockApps!.SequenceEqual(new[] { "a", "b" }), "sites from an older version stay pinned");
var none = System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Apps":[{"Id":"a"}],"DockApps":[]}""")!.Normalize();
Check(none.DockApps!.Count == 0, "unpinning everything survives a restart");
var stale = System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Apps":[{"Id":"a"}],"DockApps":["gone","a","a"]}""")!.Normalize();
Check(stale.DockApps!.SequenceEqual(new[] { "a" }), "unknown and duplicate pins are dropped");

// Launchpad search and paging
Check(LaunchpadLayout.Matches(new WebApp { Name = "Đọc Báo" }, "doc bao"), "search ignores Vietnamese accents");
Check(LaunchpadLayout.Matches(new WebApp { Name = "X", Url = "https://github.com/" }, "GitHub"), "search looks at the address");
Check(!LaunchpadLayout.Matches(new WebApp { Name = "YouTube" }, "zalo"), "search misses");
Check(LaunchpadLayout.Grid(1920, 900) == (7, 5) && LaunchpadLayout.Grid(100, 100) == (1, 1), "grid fits the screen");
Check(LaunchpadLayout.Pages(0, 35) == 1 && LaunchpadLayout.Pages(35, 35) == 1 && LaunchpadLayout.Pages(36, 35) == 2, "page count");

// Dock magnification
var slots = Enumerable.Range(0, 7).Select(i => new DockMath.Slot(i * 54, 46, i != 5)).ToList();
var mid = slots[3].Left + 23;
var mag = DockMath.Magnify(slots, mid, 1.6, 130, out var gl, out var gr);
Check(Math.Abs(mag[3].Scale - 1.6) < 1e-9 && Math.Abs(mag[3].Offset) < 1e-9, "icon under pointer stays put");
Check(mag[2].Scale > 1 && mag[2].Scale < 1.6 && mag[2].Offset < 0 && mag[4].Offset > 0, "neighbours spread");
Check(mag[5].Scale == 1 && gl > 0 && gr > 0, "separator does not grow, dock widens");
for (var i = 1; i < slots.Count; i++)
{
    var prevRight = slots[i - 1].Left + 23 + mag[i - 1].Offset + 23 * mag[i - 1].Scale;
    var left = slots[i].Left + 23 + mag[i].Offset - 23 * mag[i].Scale;
    Check(left >= prevRight + 7.99, "no overlap " + i);
}

// Magic Lamp
var win = new Bounds(100, 50, 800, 600);
var slot = new Bounds(900, 1000, 72, 46);
bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
Check(Genie.At(win, slot, 0) == new Genie.Frame(50, 650, 0, 1), "lamp starts as the window");
var end = Genie.At(win, slot, 1);
var (endLeft, endRight) = Genie.Sides(win, slot, end.Pinch, end.Top);
Check(Near(end.Top, 1000) && Near(end.Bottom, 1046) && Near(endLeft, 900) && Near(endRight, 972)
      && Near(end.Opacity, 0.15), "lamp ends in the slot");
Check(Genie.At(win, slot, 0.3).Top - win.Y < 20, "the top edge waits while the sides bend");
Check(Genie.At(win, slot, 0.75).Opacity == 1, "opaque until the last quarter");
var widths = Enumerable.Range(0, 21).Select(i => Genie.Sides(win, slot, 1, win.Y + i * 47.5))
    .Select(s => s.Right - s.Left).ToList();
Check(widths.Zip(widths.Skip(1)).All(p => p.Second <= p.First + 1e-6), "funnel only narrows downwards");

// Wobble spring
var spring = new Spring { Value = 6 };
var overshot = false;
for (var i = 0; i < 300; i++) { spring.Step(0, 1 / 60.0); overshot |= spring.Value < -0.5; }
Check(overshot && spring.IsAtRest, "spring wobbles then rests");

// Icons
var (page, manifest) = IconSources.FromPage("""{"manifest":"https://a.com/m/site.json","links":[{"href":"https://a.com/f.ico","rel":"icon","sizes":""},{"href":"https://a.com/t.png","rel":"apple-touch-icon","sizes":""},{"href":"https://a.com/v.svg","rel":"icon","sizes":"any"},{"href":"data:image/png;base64,AA","rel":"icon","sizes":""}]}""");
Check(manifest == "https://a.com/m/site.json" && page.Count == 2, "page icons");
var fromManifest = IconSources.FromManifest("""{"icons":[{"src":"i.png","sizes":"192x192 512x512"},{"src":"m.png","purpose":"monochrome"}]}""", manifest!);
var ranked = IconSources.Rank(page.Concat(fromManifest));
Check(ranked.Count == 3 && ranked[0] == new IconSources.Candidate("https://a.com/m/i.png", 512)
      && ranked[1].Size == 180, "ranking");
Check(IconSources.FromPage("[1,2]").Icons.Count == 0 && IconSources.FromPage("nope").Icons.Count == 0
      && IconSources.FromManifest("[]", manifest!).Count == 0, "bad input");
Check(IconSources.Google("https://www.youtube.com/x") == "https://www.google.com/s2/favicons?domain=www.youtube.com&sz=128", "google url");
Check(IconSources.Google("http://192.168.1.2/") is null && IconSources.Google("http://localhost:3000/") is null
      && IconSources.Google("http://nas.local/") is null, "no google for private hosts");
Check(IconSources.SameSite("https://www.youtube.com/a", "https://youtube.com/")
      && !IconSources.SameSite("https://accounts.google.com/", "https://mail.google.com/"), "same site");

// Dock sliding
Check(Near(DockMotion.Slide(0, 1, 0, 0.4), 0) && Near(DockMotion.Slide(0, 1, 0.4, 0.4), 1), "slide runs from start to end");
Check(DockMotion.Slide(0, 1, 0.1, 0.4) > 0.7, "showing starts fast");
Check(DockMotion.Slide(1, 0, 0.1, 0.4) > 0.75, "hiding starts gently");
var slideSamples = Enumerable.Range(0, 41).Select(i => DockMotion.Slide(0, 1, i * 0.01, 0.4)).ToList();
Check(slideSamples.Zip(slideSamples.Skip(1)).All(p => p.Second >= p.First - 1e-9), "slide never goes backwards");
Check(Near(DockMotion.SlideSeconds(0, 1), DockMotion.ShowSeconds) && Near(DockMotion.SlideSeconds(1, 0), DockMotion.HideSeconds)
      && Near(DockMotion.SlideSeconds(0.5, 1), DockMotion.ShowSeconds / 2), "half a slide takes half the time");
Check(Near(DockMotion.Out(0), 0) && Near(DockMotion.Out(1), 1) && Near(DockMotion.Out(2), 1), "ease-out is clamped");

// Dock visibility: Always Show / Auto-hide / hidden over full screen
Check(!DockVisibility.IsHidden(false, true, false, false), "always show stays visible");
Check(DockVisibility.IsHidden(true, true, false, false) && !DockVisibility.IsHidden(true, true, false, true), "auto-hide waits for the pointer");
Check(DockVisibility.IsHidden(false, true, true, false), "always show still hides over a full-screen page");
Check(!DockVisibility.IsHidden(false, true, true, true), "pushing the edge brings it back over a full-screen page");
Check(!DockVisibility.IsHidden(false, false, true, false), "full-screen hiding can be turned off");
Check(DockVisibility.Reserved(false, 96) == 96 && DockVisibility.Reserved(true, 96) == 0, "only Always Show reserves space");

// Release versions
Check(ReleaseVersion.IsNewer("26.12.4", "26.12.3") && ReleaseVersion.IsNewer("27.01.1", "26.12.9"), "newer release");
Check(ReleaseVersion.IsNewer("26.12.10", "26.12.9"), "numbers, not text, are compared");
Check(!ReleaseVersion.IsNewer("26.12.3", "26.12.3") && !ReleaseVersion.IsNewer("26.11.8", "26.12.1"), "same or older is not an update");
Check(ReleaseVersion.Parse("v26.12.3+abc") == new Version(26, 12, 3) && ReleaseVersion.Parse("26.12.3-beta") == new Version(26, 12, 3), "tag decorations");
Check(ReleaseVersion.Parse("dev") is null && ReleaseVersion.Parse("") is null && ReleaseVersion.Parse("1") is null
      && ReleaseVersion.Parse("a.b.c") is null && !ReleaseVersion.IsNewer("latest", "26.12.3"), "not a version");

// GitHub release
using var release = System.Text.Json.JsonDocument.Parse("""
{"tag_name":"26.12.4","body":"notes","html_url":"https://github.com/x/y/releases/tag/26.12.4","draft":false,
 "assets":[{"name":"web-untill-26.12.4-setup.exe.sha256","browser_download_url":"https://github.com/h"},
           {"name":"web-untill-26.12.4-setup.exe","browser_download_url":"https://github.com/s","size":1234}]}
""");
var found = Updater.Parse(release.RootElement, "26.12.3");
Check(found is { Tag: "26.12.4", SetupUrl: "https://github.com/s", Size: 1234, HashUrl: "https://github.com/h" }, "release: installer and hash found");
Check(Updater.Parse(release.RootElement, "26.12.4") is null, "release: already up to date");
using var zipOnly = System.Text.Json.JsonDocument.Parse("""{"tag_name":"26.12.4","assets":[{"name":"web-untill-26.12.4-x64.zip","browser_download_url":"https://github.com/z"}]}""");
Check(Updater.Parse(zipOnly.RootElement, "26.12.3") is null, "release: no installer attached");
using var insecure = System.Text.Json.JsonDocument.Parse("""{"tag_name":"26.12.4","assets":[{"name":"a-setup.exe","browser_download_url":"http://evil/a.exe"}]}""");
Check(Updater.Parse(insecure.RootElement, "26.12.3") is null, "release: only https downloads");
using var junk = System.Text.Json.JsonDocument.Parse("[1,2]");
Check(Updater.Parse(junk.RootElement, "26.12.3") is null, "release: bad input");

// Finder: natural order
var natural = new[] { "file10.txt", "file2.txt", "File1.txt", "a", "10", "9", "file02.txt" };
Array.Sort(natural, NaturalComparer.Instance);
Check(natural.SequenceEqual(new[] { "9", "10", "a", "File1.txt", "file02.txt", "file2.txt", "file10.txt" }), "natural order: numbers by value");
Check(NaturalComparer.Instance.Compare("abc", "ABC") == 0 && NaturalComparer.Instance.Compare("a1", "a") > 0, "natural order: case-insensitive, shorter first");
Check(NaturalComparer.Instance.Compare("x99999999999999999999999", "x100000000000000000000000") < 0, "natural order: huge numbers do not overflow");

// Finder: history
var history = new NavHistory<string>();
Check(!history.HasCurrent && !history.CanGoBack && !history.CanGoForward && !history.Back(), "history: empty");
history.Go("a");
history.Go("b");
history.Go("b");
history.Go("c");
Check(history.Current == "c" && history.CanGoBack && !history.CanGoForward, "history: go (same place twice counts once)");
Check(history.Back() && history.Back() && history.Current == "a" && !history.Back(), "history: back to the start");
Check(history.Forward() && history.Current == "b" && history.CanGoForward, "history: forward");
history.Go("d");
Check(history.Current == "d" && !history.CanGoForward && history.Back() && history.Current == "b", "history: new place drops the forward list");
var longHistory = new NavHistory<int>();
for (var i = 0; i < 250; i++) longHistory.Go(i);
var steps = 0;
while (longHistory.Back()) steps++;
Check(steps == 99 && longHistory.Current == 150, "history: keeps the last 100 places");

// Finder: selection
var sel = new Selection();
sel.Click(2, ctrl: false, shift: false);
sel.Click(5, ctrl: false, shift: true);
Check(sel.Indices.SequenceEqual(new[] { 2, 3, 4, 5 }) && sel.Anchor == 2 && sel.Active == 5, "selection: shift range");
sel.Click(8, ctrl: true, shift: false);
Check(sel.Count == 5 && sel.Contains(8) && sel.Anchor == 8, "selection: ctrl adds");
sel.Click(3, ctrl: true, shift: false);
Check(!sel.Contains(3) && sel.Count == 4, "selection: ctrl toggles off");
sel.Click(1, ctrl: false, shift: false);
Check(sel.Indices.SequenceEqual(new[] { 1 }), "selection: plain click replaces");
sel.Click(0, ctrl: false, shift: true);
Check(sel.Indices.SequenceEqual(new[] { 0, 1 }), "selection: shift goes back from the anchor");
sel.SelectAll(4);
Check(sel.Count == 4, "selection: select all");
sel.Clear();
Check(sel.Count == 0 && sel.Active == -1, "selection: clear");

// Finder: sorting and kinds
var when = new DateTime(2026, 1, 1);
FinderEntry Entry(string name, bool folder = false, long size = 0, int day = 0) => new()
{
    Name = name, FullPath = "/x/" + name, IsFolder = folder, Size = size, Modified = when.AddDays(day),
};
var mixed = new[] { Entry("b.txt", size: 5, day: 2), Entry("Zeta", folder: true), Entry("a10.png", size: 50, day: 1), Entry("a2.png", size: 7, day: 3), Entry("Alpha", folder: true) };
Check(FileSorting.Sort(mixed, SortKey.Name, true).Select(e => e.Name).SequenceEqual(new[] { "Alpha", "Zeta", "a2.png", "a10.png", "b.txt" }), "sort: name, folders first");
Check(FileSorting.Sort(mixed, SortKey.Name, false).Select(e => e.Name).SequenceEqual(new[] { "Zeta", "Alpha", "b.txt", "a10.png", "a2.png" }), "sort: name descending keeps folders first");
Check(FileSorting.Sort(mixed, SortKey.Size, false).Select(e => e.Name).Take(4).SequenceEqual(new[] { "Zeta", "Alpha", "a10.png", "a2.png" }), "sort: size");
Check(FileSorting.Sort(mixed, SortKey.Modified, true).Select(e => e.Name).Skip(2).SequenceEqual(new[] { "a10.png", "b.txt", "a2.png" }), "sort: date modified");
Check(FileKinds.Kind(Entry("x.PNG")) == "Ảnh PNG" && FileKinds.Kind(Entry("x", folder: true)) == "Thư mục" && FileKinds.Kind(Entry("x.abc")) == "Tệp ABC" && FileKinds.Kind(Entry("x")) == "Tệp", "kinds");
Check(FileKinds.WantsThumbnail(Entry("x.jpg")) && !FileKinds.WantsThumbnail(Entry("x.txt")) && !FileKinds.WantsThumbnail(Entry("x.jpg") with { IsPlaceholder = true }), "thumbnails: not for cloud placeholders");
Check(SizeFormat.Format(0) == "0 byte" && SizeFormat.Format(1023) == "1023 byte" && SizeFormat.Format(1536) == "1,5 KB"
      && SizeFormat.Format(340 * 1024) == "340 KB" && SizeFormat.Format(5L * 1024 * 1024 * 1024) == "5,0 GB", "size format");

// Finder: names
Check(FileNames.Validate("báo cáo.docx") == null && FileNames.Validate("a b") == null && FileNames.Validate(".gitignore") == null, "name: valid");
Check(FileNames.Validate("") != null && FileNames.Validate("   ") != null && FileNames.Validate(null) != null, "name: empty");
Check(FileNames.Validate("a/b") != null && FileNames.Validate("a:b") != null && FileNames.Validate("a?") != null && FileNames.Validate("a\"b") != null, "name: forbidden characters");
Check(FileNames.Validate("a.") != null && FileNames.Validate("a ") != null && FileNames.Validate("..") != null, "name: trailing dot or space");
Check(FileNames.Validate("CON") != null && FileNames.Validate("nul.txt") != null && FileNames.Validate("com1") != null && FileNames.Validate("console") == null, "name: reserved names");
Check(FileNames.Validate(new string('a', 256)) != null && FileNames.Validate(new string('a', 255)) == null, "name: length");
var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Thư mục mới", "Thư mục mới 2", "cv.pdf", "cv 2.pdf" };
Check(FileNames.Unique("Thư mục mới", taken.Contains, true) == "Thư mục mới 3", "unique: folder");
Check(FileNames.Unique("cv.pdf", taken.Contains, false) == "cv 3.pdf" && FileNames.Unique("new.txt", taken.Contains, false) == "new.txt", "unique: file keeps its extension");
Check(FileNames.StemLength("report.final.docx", false) == 12 && FileNames.StemLength("a.b", true) == 3 && FileNames.StemLength(".env", false) == 4, "rename selects the stem");

// Finder: paths
var work = Path.Combine(Path.GetTempPath(), "wu-" + Guid.NewGuid().ToString("N"));
var below = Path.Combine(work, "a", "b");
Check(PathRules.IsSameOrInside(work, below) && PathRules.IsSameOrInside(work, work) && PathRules.IsSameOrInside(work + Path.DirectorySeparatorChar, below), "paths: inside");
Check(!PathRules.IsSameOrInside(Path.Combine(work, "a"), Path.Combine(work, "ab")) && !PathRules.IsSameOrInside(below, work), "paths: a sibling with the same prefix is not inside");
Check(PathRules.IsSameOrInside(work.ToUpperInvariant(), below.ToLowerInvariant()) == OperatingSystem.IsWindows() || !OperatingSystem.IsWindows(), "paths: case does not matter on Windows");
Check(PathRules.Parent(below) == Path.Combine(work, "a") && PathRules.SameFolder(work, work + Path.DirectorySeparatorChar), "paths: parent and same folder");
var sourceFolder = new FinderEntry { Name = "a", FullPath = Path.Combine(work, "a"), IsFolder = true };
var sourceFile = new FinderEntry { Name = "f.txt", FullPath = Path.Combine(work, "f.txt") };
Check(PathRules.CheckTransfer(new[] { sourceFolder }, below) != null && PathRules.CheckTransfer(new[] { sourceFolder }, sourceFolder.FullPath) != null, "transfer: folder into itself or below is refused");
Check(PathRules.CheckTransfer(new[] { sourceFolder, sourceFile }, Path.Combine(work, "other")) == null && PathRules.CheckTransfer(new[] { sourceFile }, Path.Combine(work, "a")) == null, "transfer: other targets are fine");

// Finder: Google shortcuts
const string docId = "1AbCdEfGhIjKlMnOpQrStUvWxYz-_0123456789";
var gdoc = GoogleShortcut.Parse("Báo cáo.gdoc", "{\"url\": \"https://docs.google.com/open?id=" + docId + "\", \"doc_id\": \"" + docId + "\", \"email\": \"a@b.c\"}");
Check(gdoc is { Title: "Báo cáo" } && gdoc.Url == "https://docs.google.com/document/d/" + docId + "/edit", "gdoc: from doc_id");
Check(GoogleShortcut.Parse("b.gsheet", "{\"doc_id\":\"" + docId + "\"}")?.Url == "https://docs.google.com/spreadsheets/d/" + docId + "/edit", "gsheet url");
Check(GoogleShortcut.Parse("c.GSLIDES", "{\"doc_id\":\"" + docId + "\"}")?.Url == "https://docs.google.com/presentation/d/" + docId + "/edit", "gslides url, extension in any case");
Check(GoogleShortcut.Parse("d.gdoc", "{\"url\":\"https://docs.google.com/document/d/" + docId + "/edit?usp=drivesdk\"}")?.Id == docId, "gdoc: id from url when doc_id is missing");
Check(GoogleShortcut.Parse("e.gdoc", "{\"url\":\"https://docs.google.com/open?id=" + docId + "\"}")?.Id == docId, "gdoc: id from open?id=");
Check(GoogleShortcut.Parse("f.gdoc", "{\"url\":\"https://evil.example/document/d/" + docId + "/edit\"}") is null, "gdoc: other hosts are ignored");
Check(GoogleShortcut.Parse("g.gdoc", "{\"doc_id\":\"../../x\"}") is null && GoogleShortcut.Parse("g.gdoc", "{\"doc_id\":\"abc\"}") is null, "gdoc: bad ids");
Check(GoogleShortcut.Parse("h.gdoc", "{\"doc_id\":\"" + docId + "/edit?x=1#\"}") is null, "gdoc: id with url characters");
Check(GoogleShortcut.Parse("i.gdoc", "not json") is null && GoogleShortcut.Parse("i.gdoc", "[1]") is null && GoogleShortcut.Parse("i.gdoc", "{}") is null && GoogleShortcut.Parse("i.txt", "{\"doc_id\":\"" + docId + "\"}") is null, "gdoc: not a shortcut");
Check(GoogleShortcut.Parse("j.gdoc", "{\"doc_id\":\"" + docId + "\",\"pad\":\"" + new string('x', 70_000) + "\"}") is null, "gdoc: oversized file");
Check(GoogleShortcut.IsAllowed("https://docs.google.com/document/d/x/edit") && !GoogleShortcut.IsAllowed("http://docs.google.com/") && !GoogleShortcut.IsAllowed("https://docs.google.com.evil.com/")
      && !GoogleShortcut.IsAllowed("https://user@docs.google.com/") && !GoogleShortcut.IsAllowed("https://docs.google.com:8443/") && !GoogleShortcut.IsAllowed("javascript:alert(1)"), "gdoc: allowed destinations");

// Finder: folder listing, on throwaway files only
Directory.CreateDirectory(Path.Combine(work, "Thư mục", "bên trong"));
File.WriteAllText(Path.Combine(work, "a.txt"), "hello");
var hiddenFile = Path.Combine(work, ".hidden");
File.WriteAllText(hiddenFile, "x");
// Windows hides by attribute (on Linux and macOS a leading dot already hides it).
File.SetAttributes(hiddenFile, File.GetAttributes(hiddenFile) | FileAttributes.Hidden);
File.WriteAllText(Path.Combine(work, "Thư mục", "sub.txt"), "x");
var listing = FolderLister.List(work, CancellationToken.None);
Check(listing.Error == ListError.None && listing.Entries.Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(new[] { "Thư mục", "a.txt" }), "list: hidden entries are left out, nothing below is read");
Check(listing.Entries.First(e => e.Name == "a.txt") is { IsFolder: false, Size: 5 } && listing.Entries.First(e => e.IsFolder).FullPath == Path.Combine(work, "Thư mục"), "list: size and full path");
Check(FolderLister.List(Path.Combine(work, "không-có"), CancellationToken.None).Error == ListError.NotFound, "list: missing folder");
var cancelled = new CancellationTokenSource();
cancelled.Cancel();
var cancelledOk = false;
try { FolderLister.List(work, cancelled.Token); } catch (OperationCanceledException) { cancelledOk = true; }
Check(cancelledOk, "list: cancel");
Check(FolderLister.IsPlaceholder((FileAttributes)0x00400000) && FolderLister.IsPlaceholder((FileAttributes)0x00040000) && !FolderLister.IsPlaceholder(FileAttributes.Archive | FileAttributes.ReadOnly), "list: cloud placeholder attributes");
var big = Path.Combine(work, "big");
Directory.CreateDirectory(big);
for (var i = 0; i < 10_000; i++) File.WriteAllBytes(Path.Combine(big, $"f{i}.dat"), Array.Empty<byte>());
var clock = System.Diagnostics.Stopwatch.StartNew();
var bigList = FolderLister.List(big, CancellationToken.None);
var bigSorted = FileSorting.Sort(bigList.Entries, SortKey.Name, true);
Check(bigList.Entries.Count == 10_000 && bigSorted[0].Name == "f0.dat" && bigSorted[10_000 - 1].Name == "f9999.dat" && clock.ElapsedMilliseconds < 5000, "list: 10,000 files, listed and sorted quickly");
Directory.Delete(work, recursive: true); // only the throwaway folder made above

// Spaces: every window lives in exactly one desktop
var spaces = new SpaceModel(2);
Check(spaces.Spaces.Count == 2 && spaces.ActiveIndex == 0 && spaces.StageManager, "spaces: start with the asked number");
Check(new SpaceModel(0).Spaces.Count == 1 && new SpaceModel(99).Spaces.Count == SpaceModel.Max, "spaces: count is kept in range");
spaces.AddWindow(1);
spaces.AddWindow(2);
Check(spaces.SpaceOf(1) == spaces.Active && spaces.Stage.IsVisible(2) && !spaces.Stage.IsVisible(1), "spaces: new windows go to the desktop in front");
Check(spaces.Switch(1) && spaces.ActiveIndex == 1 && !spaces.Stage.Visible.Any(), "spaces: another desktop starts empty");
Check(!spaces.Switch(1) && !spaces.Switch(5) && !spaces.Switch(-1) && spaces.ActiveIndex == 1, "spaces: switching to nowhere or to itself does nothing");
spaces.AddWindow(3);
spaces.Switch(0);
var popupSpace = spaces.AddWindow(4, opener: 3);
Check(popupSpace == spaces.Spaces[1] && spaces.Spaces[1].Stage.StageOf(4) == spaces.Spaces[1].Stage.StageOf(3), "spaces: a popup stays with the window that opened it");
Check(spaces.Stage.Has(1) && !spaces.Stage.Has(3) && spaces.SpaceOf(99) is null, "spaces: a window is only in one desktop");
Check(spaces.MoveWindow(2, 1) && spaces.SpaceOf(2) == spaces.Spaces[1] && !spaces.Spaces[0].Stage.Has(2), "spaces: move a window");
Check(!spaces.MoveWindow(2, 1) && !spaces.MoveWindow(2, 7) && !spaces.MoveWindow(42, 0), "spaces: moving nowhere does nothing");
spaces.Spaces[0].Stage.Minimize(1);
spaces.MoveWindow(1, 1);
Check(spaces.Spaces[1].Stage.IsMinimized(1) && spaces.Spaces[0].Stage.All.Count == 0, "spaces: a minimized window stays minimized when moved");
spaces.StageManager = false;
Check(spaces.Spaces.All(x => !x.Stage.Enabled), "spaces: Stage Manager is one switch for all");
var more = spaces.Add()!;
Check(!more.Stage.Enabled && spaces.Spaces.Count == 3, "spaces: a new desktop follows Stage Manager too");
Check(spaces.Switch(2) && spaces.Remove(2) == spaces.Spaces[1] && spaces.ActiveIndex == 1 && spaces.Spaces.Count == 2, "spaces: removing the desktop in front shows the one before it");
Check(spaces.Remove(0) == spaces.Spaces[0] && spaces.Spaces.Count == 1 && spaces.Active.Stage.Has(1) && spaces.Active.Stage.Has(4)
      && spaces.Active.Stage.IsMinimized(1), "spaces: windows of a removed desktop move over, minimized ones stay minimized");
Check(!spaces.CanRemove && spaces.Remove(0) is null, "spaces: the last desktop cannot be removed");
spaces.Close(4);
Check(!spaces.Stage.Has(4) && spaces.SpaceOf(4) is null, "spaces: close a window wherever it is");
var full = new SpaceModel(SpaceModel.Max);
Check(!full.CanAdd && full.Add() is null, "spaces: there is a limit");
var behind = new SpaceModel(3);
behind.Switch(2);
behind.Remove(0);
Check(behind.ActiveIndex == 1 && behind.Spaces.Count == 2, "spaces: removing one behind the active desktop keeps the same desktop in front");
var keptSpaces = Settings.CreateDefault();
keptSpaces.SpaceCount = 100;
Check(keptSpaces.Normalize().SpaceCount == SpaceModel.Max, "spaces: saved count is kept in range");
Check(System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Apps":[]}""")!.Normalize().SpaceCount == 1, "spaces: older settings have one desktop");

// Mission Control layout
Check(MissionLayout.Cards(0, 800, 600, 1.6, 20, 500).Count == 0, "mission: nothing to lay out");
foreach (var n in new[] { 1, 2, 3, 5, 8, 13 })
{
    var cards = MissionLayout.Cards(n, 1600, 700, 1.6, 24, 520);
    var inside = cards.All(c => c.X >= -1e-6 && c.Y >= -1e-6 && c.X + c.Width <= 1600 + 1e-6 && c.Y + c.Height <= 700 + 1e-6);
    var apart = true;
    for (var i = 0; i < cards.Count; i++)
        for (var j = i + 1; j < cards.Count; j++)
            apart &= cards[i].X + cards[i].Width <= cards[j].X + 1e-6 || cards[j].X + cards[j].Width <= cards[i].X + 1e-6
                     || cards[i].Y + cards[i].Height <= cards[j].Y + 1e-6 || cards[j].Y + cards[j].Height <= cards[i].Y + 1e-6;
    Check(cards.Count == n && inside && apart && cards.All(c => c.Width <= 520 + 1e-6), $"mission: {n} cards fit, apart, within the cap");
}
var one = MissionLayout.Cards(1, 1000, 600, 1.6, 20, 500)[0];
Check(Near(one.X + one.Width / 2, 500) && Near(one.Y + one.Height / 2, 300) && Near(one.Width, 500), "mission: a single card is centered and capped");
Check(MissionLayout.Cards(4, 1000, 600, 1.6, 20, 2000).Select(c => c.Width).Distinct().Count() == 1, "mission: cards are the same size");

// Profile
Check(Profile.Clean("  Vinh   Du  ") == "Vinh Du" && Profile.Clean(null) == "" && Profile.Clean(new string('a', 99)).Length == Profile.MaxNameLength, "profile: name is cleaned and capped");
Check(Profile.Initial("vinh") == "V" && Profile.Initial("  đức") == "Đ" && Profile.Initial("") == "?" && Profile.Initial("!!") == "?" && Profile.Initial("9lives") == "9", "profile: initial letter");
Check(Profile.Hue("Vinh") == Profile.Hue("Vinh") && Profile.Hue("Vinh") is >= 0 and < Profile.Hues && Profile.Hue("") == 0, "profile: hue is stable and in range");
Check(Profile.IsPicture("C:\\x\\a.PNG") && Profile.IsPicture("b.jpeg") && Profile.IsPicture("c.webp") && !Profile.IsPicture("d.txt") && !Profile.IsPicture("noext"), "profile: picture types");
var me = new Settings { UserName = "  An  ", AvatarFile = "avatar-1.png" }.Normalize();
Check(me.UserName == "An" && me.DisplayName == "An" && me.AvatarFile == "avatar-1.png", "profile: name and avatar kept");
Check(new Settings { UserName = "   " }.Normalize().UserName is null && new Settings { UserName = "" }.Normalize().DisplayName.Length > 0, "profile: empty name falls back to the Windows user");
Check(new Settings { AvatarFile = "..\\..\\evil.png" }.Normalize().AvatarFile is null && new Settings { AvatarFile = "a/b.png" }.Normalize().AvatarFile is null
      && new Settings { AvatarFile = "" }.Normalize().AvatarFile is null, "profile: avatar path cannot escape its folder");
var saved = System.Text.Json.JsonSerializer.Serialize(me);
Check(!saved.Contains("DisplayName") && System.Text.Json.JsonSerializer.Deserialize<Settings>(saved)!.Normalize().UserName == "An", "profile: round trip, display name is not stored");

// Settings pages and search
Check(SettingsCatalog.All.Count == Enum.GetValues<SettingsPage>().Length && SettingsCatalog.All.Select(e => e.Page).Distinct().Count() == SettingsCatalog.All.Count, "settings: every page is listed once");
Check(SettingsCatalog.Search("").Count == SettingsCatalog.All.Count && SettingsCatalog.Search("   ").Count == SettingsCatalog.All.Count, "settings: empty search lists all");
Check(SettingsCatalog.Search("wallpaper").Select(e => e.Page).SequenceEqual(new[] { SettingsPage.Wallpaper }), "settings: English keyword");
Check(SettingsCatalog.Search("anh dai dien").Select(e => e.Page).SequenceEqual(new[] { SettingsPage.Profile }), "settings: search ignores accents");
Check(SettingsCatalog.Search("Hình NỀN").Any(e => e.Page == SettingsPage.Wallpaper) && SettingsCatalog.Search("stage").Any(e => e.Page == SettingsPage.Desktop), "settings: case and Vietnamese");
Check(SettingsCatalog.Search("tu dong khoi dong").Any(e => e.Page == SettingsPage.General) && SettingsCatalog.Search("khoi dong zzz").Count == 0, "settings: every word has to match");
Check(SettingsCatalog.Search("xyzxyz").Count == 0, "settings: no match");
Check(SettingsCatalog.Shortcuts.Count >= 10 && SettingsCatalog.Shortcuts.All(s => s.Keys.Length > 0 && s.What.Length > 0) && SettingsCatalog.Shortcuts.Select(s => s.Keys).Distinct().Count() == SettingsCatalog.Shortcuts.Count, "settings: shortcut list is complete and unique");

// Settings patch (the Settings page is HTML, so values arrive as untrusted JSON)
static System.Text.Json.JsonElement J(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement.Clone();
var patched = new Settings();
Check(SettingsPatch.Apply(patched, "wobbly", J("false")) == PatchResult.Applied && !patched.Wobbly, "patch: switch turned off");
Check(SettingsPatch.Apply(patched, "dockAutoHide", J("false")) == PatchResult.Applied && !patched.DockAutoHide, "patch: dock mode");
Check(SettingsPatch.Apply(patched, "suspendMinutes", J("15")) == PatchResult.Applied && patched.SuspendMinutes == 15, "patch: minutes");
Check(SettingsPatch.Apply(patched, "wallpaperMinutes", J("0")) == PatchResult.Applied && patched.WallpaperMinutes == 0, "patch: zero minutes means off");
Check(SettingsPatch.Apply(patched, "wobbly", J("\"yes\"")) == PatchResult.Invalid && SettingsPatch.Apply(patched, "wobbly", J("1")) == PatchResult.Invalid, "patch: a switch needs true or false");
Check(SettingsPatch.Apply(patched, "suspendMinutes", J("-1")) == PatchResult.Invalid && SettingsPatch.Apply(patched, "suspendMinutes", J("99999")) == PatchResult.Invalid
      && SettingsPatch.Apply(patched, "suspendMinutes", J("1.5")) == PatchResult.Invalid && SettingsPatch.Apply(patched, "suspendMinutes", J("true")) == PatchResult.Invalid
      && patched.SuspendMinutes == 15, "patch: minutes out of range or not whole change nothing");
var before = System.Text.Json.JsonSerializer.Serialize(patched);
Check(SettingsPatch.Apply(patched, "apps", J("[]")) == PatchResult.Unknown && SettingsPatch.Apply(patched, "avatarFile", J("\"x\"")) == PatchResult.Unknown
      && SettingsPatch.Apply(patched, "", J("true")) == PatchResult.Unknown && System.Text.Json.JsonSerializer.Serialize(patched) == before, "patch: keys that are not listed are refused");

// Viewer: which files open inside web-untill, and byte ranges for seeking in video
Check(ViewKinds.ByExtension(".PNG") == ViewKind.Image && ViewKinds.ByExtension(".mp4") == ViewKind.Video && ViewKinds.ByExtension(".flac") == ViewKind.Audio
      && ViewKinds.ByExtension(".pdf") == ViewKind.Pdf && ViewKinds.ByExtension(".cs") == ViewKind.Text, "viewer: kinds by extension");
Check(ViewKinds.ByExtension(".exe") == ViewKind.None && ViewKinds.ByExtension(".docx") == ViewKind.None && ViewKinds.ByExtension("") == ViewKind.None, "viewer: programs and Office files are not viewable");
Check(ViewKinds.MimeOf(".html", ViewKind.Text).StartsWith("text/plain"), "viewer: html is served as plain text so it never runs");
Check(ViewKinds.MimeOf(".svg", ViewKind.Image) == "image/svg+xml", "viewer: svg is an image");
Check(ViewKinds.LooksLikeText("xin chào\nline"u8) && !ViewKinds.LooksLikeText(new byte[] { 0x4D, 0x5A, 0, 3 }) && ViewKinds.LooksLikeText(ReadOnlySpan<byte>.Empty), "viewer: text sniffing");
Check(System.Text.Encoding.UTF8.GetString(ViewKinds.ToUtf8(new byte[] { 0xEF, 0xBB, 0xBF, 0x68, 0x69 })) == "hi", "viewer: UTF-8 mark removed");
Check(System.Text.Encoding.UTF8.GetString(ViewKinds.ToUtf8(System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes("Việt")).ToArray())) == "Việt", "viewer: UTF-16 converted");
Check(System.Text.Encoding.UTF8.GetString(ViewKinds.ToUtf8(new byte[] { 0x61, 0xFF, 0x62 })) == "a\uFFFDb", "viewer: bad bytes do not break the page");
Check(ByteRange.Parse("bytes=0-99", 1000, out _) == (0, 99) && ByteRange.Parse("bytes=500-", 1000, out _) == (500, 999)
      && ByteRange.Parse("bytes=-100", 1000, out _) == (900, 999) && ByteRange.Parse("bytes=900-5000", 1000, out _) == (900, 999), "range: normal forms");
Check(ByteRange.Parse(null, 1000, out _) is null && ByteRange.Parse("bytes=0-1,5-6", 1000, out _) is null && ByteRange.Parse("items=0-1", 1000, out _) is null
      && ByteRange.Parse("bytes=9-3", 1000, out _) is null && ByteRange.Parse("bytes=x-y", 1000, out _) is null, "range: unusable headers mean the whole file");
var pastEnd = ByteRange.Parse("bytes=1000-", 1000, out var beyond);
Check(pastEnd is null && beyond && !ByteRange.Parse("bytes=0-1", 0, out var emptyBeyond).HasValue && !emptyBeyond, "range: beyond the end is refused");

Console.WriteLine(failures == 0 ? "All tests passed" : $"{failures} test(s) failed");
return failures == 0 ? 0 : 1;
