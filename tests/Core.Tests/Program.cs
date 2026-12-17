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

Console.WriteLine(failures == 0 ? "All tests passed" : $"{failures} test(s) failed");
return failures == 0 ? 0 : 1;
