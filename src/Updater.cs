using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FSMigrator {
public sealed class ReleaseInfo {
 public string Version, Tag, Name, Notes, PageUrl, SetupUrl, HashUrl;
 public bool Prerelease;
}

/// <summary>
/// Self-update through GitHub Releases of DenisUgarov/Flight-Bridge.
/// Every release carries FlightBridge-Setup.exe and SHA256.txt (built by .github/workflows/release.yml).
/// The installer is downloaded, its SHA-256 is checked against SHA256.txt, then it is started with
/// "/update &lt;pid&gt;": it waits for this program to exit, replaces the files silently and starts the new version.
/// </summary>
public static class Updater {
 public const string Repository = "DenisUgarov/Flight-Bridge";
 public const string SetupAsset = "FlightBridge-Setup.exe";
 public const string HashAsset = "SHA256.txt";
 public static string ReleasesPage { get { return "https://github.com/" + Repository + "/releases"; } }

 static WebClient Client() {
  ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
  var client = new WebClient();
  client.Headers[HttpRequestHeader.UserAgent] = "FlightBridge/" + BuildInfo.Version;
  client.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
  return client;
 }

 /// <summary>Compares "0.5.2", "v0.5.10", "0.6.0-beta.1". A pre-release suffix sorts before the plain version.</summary>
 public static int CompareVersions(string a, string b) {
  string[] pa = Clean(a).Split('-'), pb = Clean(b).Split('-');
  int[] na = Numbers(pa[0]), nb = Numbers(pb[0]);
  for (int i = 0; i < Math.Max(na.Length, nb.Length); i++) {
   int x = i < na.Length ? na[i] : 0, y = i < nb.Length ? nb[i] : 0;
   if (x != y) return x.CompareTo(y);
  }
  bool sa = pa.Length > 1, sb = pb.Length > 1;
  if (sa != sb) return sa ? -1 : 1;
  return sa ? string.CompareOrdinal(pa[1], pb[1]) : 0;
 }
 static string Clean(string v) { v = (v ?? "").Trim(); return v.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? v.Substring(1) : v; }
 static int[] Numbers(string v) { return v.Split('.').Select(p => { int n; return int.TryParse(p, out n) ? n : 0; }).ToArray(); }

 /// <summary>Beta channel: also offer GitHub pre-releases. Stable channel: only normal releases.
 /// While the program is 0.x every release is a beta, so 0.x builds default to the beta channel.</summary>
 public static bool DefaultBeta { get { return CompareVersions(BuildInfo.Version, "1.0.0") < 0; } }

 /// <summary>Parses the GitHub "list releases" JSON and returns the newest release that has an installer.</summary>
 public static ReleaseInfo Newest(string releasesJson) { return Newest(releasesJson, true); }
 public static ReleaseInfo Newest(string releasesJson, bool includePrerelease) {
  var list = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<List<Dictionary<string, object>>>(releasesJson);
  var found = new List<ReleaseInfo>();
  foreach (var r in list) {
   if (Get(r, "draft") is bool && (bool)Get(r, "draft")) continue;
   string tag = Get(r, "tag_name") as string;
   if (tag == null || !Regex.IsMatch(Clean(tag), @"^\d+(\.\d+)*(-[0-9A-Za-z.]+)?$")) continue;
   var info = new ReleaseInfo { Tag = tag, Version = Clean(tag), Name = Get(r, "name") as string ?? tag, Notes = Get(r, "body") as string ?? "", PageUrl = Get(r, "html_url") as string ?? ReleasesPage, Prerelease = Get(r, "prerelease") is bool && (bool)Get(r, "prerelease") };
   var assets = Get(r, "assets") as System.Collections.IEnumerable;
   if (assets != null) foreach (var item in assets) {
    var asset = item as Dictionary<string, object>; if (asset == null) continue;
    string name = Get(asset, "name") as string, url = Get(asset, "browser_download_url") as string;
    if (url == null || !url.StartsWith("https://github.com/" + Repository + "/releases/download/", StringComparison.OrdinalIgnoreCase)) continue;
    if (string.Equals(name, SetupAsset, StringComparison.OrdinalIgnoreCase)) info.SetupUrl = url;
    if (string.Equals(name, HashAsset, StringComparison.OrdinalIgnoreCase)) info.HashUrl = url;
   }
   if (info.Prerelease && !includePrerelease) continue;
   if (info.SetupUrl != null && info.HashUrl != null) found.Add(info);
  }
  return found.OrderByDescending(x => x.Version, Comparer<string>.Create(CompareVersions)).FirstOrDefault();
 }
 static object Get(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) ? v : null; }

 /// <summary>Returns a newer release than the running version, or null. Throws on network errors.</summary>
 public static ReleaseInfo CheckForUpdate() { return CheckForUpdate(DefaultBeta); }
 public static ReleaseInfo CheckForUpdate(bool includePrerelease) {
  using (var client = Client()) {
   string json = client.DownloadString("https://api.github.com/repos/" + Repository + "/releases?per_page=20");
   var newest = Newest(json, includePrerelease);
   return newest != null && CompareVersions(newest.Version, BuildInfo.Version) > 0 ? newest : null;
  }
 }

 /// <summary>Finds the expected hash of a file in SHA256.txt ("HASH  name" or "HASH *name" per line).</summary>
 public static string ExpectedHash(string sha256Text, string fileName) {
  foreach (var line in sha256Text.Split('\n')) {
   var m = Regex.Match(line.Trim(), @"^([0-9A-Fa-f]{64})\s+\*?(.+)$");
   if (m.Success && string.Equals(Path.GetFileName(m.Groups[2].Value.Trim()), fileName, StringComparison.OrdinalIgnoreCase)) return m.Groups[1].Value.ToUpperInvariant();
  }
  return null;
 }

 public static string FileHash(string path) {
  using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path))
   return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
 }

 /// <summary>Downloads the installer into %TEMP% and verifies its SHA-256. Returns the installer path.</summary>
 public static string Download(ReleaseInfo release, Action<int> progress) {
  string folder = Path.Combine(Path.GetTempPath(), "FlightBridge-update", release.Version);
  Directory.CreateDirectory(folder);
  string setup = Path.Combine(folder, SetupAsset);
  using (var client = Client()) {
   string expected = ExpectedHash(client.DownloadString(release.HashUrl), SetupAsset);
   if (expected == null) throw new IOException("SHA256.txt does not list " + SetupAsset + ".");
   if (progress != null) client.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage);
   string partial = setup + ".part";
   var task = client.DownloadFileTaskAsync(new Uri(release.SetupUrl), partial);
   task.Wait();
   if (FileHash(partial) != expected) { File.Delete(partial); throw new IOException("The downloaded installer failed the SHA-256 check. Nothing was changed."); }
   if (File.Exists(setup)) File.Delete(setup);
   File.Move(partial, setup);
  }
  return setup;
 }

 /// <summary>Starts the verified installer in update mode. The caller must exit right after.</summary>
 public static void StartInstaller(string setup) {
  Process.Start(new ProcessStartInfo(setup, "/update " + Process.GetCurrentProcess().Id) { UseShellExecute = true });
 }
}
}
