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

Console.WriteLine(failures == 0 ? "All tests passed" : $"{failures} test(s) failed");
return failures == 0 ? 0 : 1;
