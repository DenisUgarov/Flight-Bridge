using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Xml.Linq;
using System.Diagnostics;
namespace FSMigrator {
public sealed class Installation {
 public string Year, Edition, InstallPath, Root, Account; public bool Active;
 public List<Profile> Profiles=new List<Profile>();
 public int Rejected;
 public List<string> RejectedFiles=new List<string>();
 public override string ToString(){return Year+" · "+Edition+" · профилей: "+Profiles.Count;}
}

/// <summary>A 2024 profile for which several 2020 profiles fit and the user may choose one.</summary>
public sealed class ProfileChoice {
 public Profile Target;
 public List<Profile> Candidates=new List<Profile>();
 public string ChosenPath;   // null = not chosen yet, "" = leave this 2024 profile unchanged
 public int Replaced;        // existing MSFS 2024 bindings the chosen source would replace
}

public sealed class AutomaticPlan {
 public List<Installation> Stores=new List<Installation>();
 public List<Plan> Changes=new List<Plan>();
 public List<string> Issues=new List<string>();
 public List<string> Notices=new List<string>();
 public List<ProfileChoice> Choices=new List<ProfileChoice>();
 /// <summary>Devices that have MSFS 2020 profiles but no saved MSFS 2024 profile yet.</summary>
 public List<string> MissingDevices=new List<string>();
 public ActionCatalog Catalog;
 public bool Ready {get{return Changes.Count>0 && Issues.Count==0;}}
}

/// <summary>Steam, MSFS 2020 or MSFS 2024 is still running.</summary>
public sealed class AppsOpenException : IOException {
 public AppsOpenException(string message):base(message){}
}

public static class AutoMigration {
 public const string SteamApp2020="1250410";
 public const string SteamApp2024="2537590";
 public const ulong SteamId64Base=76561197960265728UL;

 static string Vdf(string text,string key){var m=Regex.Match(text,"\""+Regex.Escape(key)+"\"\\s*\"([^\"]*)\"");return m.Success?m.Groups[1].Value.Replace("\\\\","\\"):null;}

 static bool LooksLikeSteam(string root){
  try{return !string.IsNullOrWhiteSpace(root)&&Directory.Exists(root)&&(Directory.Exists(Path.Combine(root,"userdata"))||Directory.Exists(Path.Combine(root,"steamapps")));}catch{return false;}
 }

 /// <summary>Registry (HKCU, then HKLM), then the default Program Files locations.</summary>
 public static string FindSteamRoot(){
  var candidates=new List<string>();
  try{using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")){if(k!=null)candidates.Add(k.GetValue("SteamPath") as string);}}catch{}
  try{using(var k=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")){if(k!=null)candidates.Add(k.GetValue("InstallPath") as string);}}catch{}
  try{candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));}catch{}
  try{candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Steam"));}catch{}
  foreach(var c in candidates)if(LooksLikeSteam(c))return Path.GetFullPath(c.Replace('/','\\'));
  return null;
 }

 public static string AccountIdFromSteamId64(string steamId64){
  ulong id;if(!ulong.TryParse(steamId64,out id)||id<SteamId64Base)return null;return (id-SteamId64Base).ToString();
 }

 /// <summary>Steam account that signed in last (config/loginusers.vdf, MostRecent "1").</summary>
 public static string MostRecentSteamAccount(string steamRoot){
  try{
   if(string.IsNullOrWhiteSpace(steamRoot))return null;
   string path=Path.Combine(steamRoot,"config","loginusers.vdf");if(!File.Exists(path))return null;
   string text=File.ReadAllText(path);
   foreach(Match block in Regex.Matches(text,"\"(7656[0-9]{13})\"\\s*\\{([^{}]*)\\}",RegexOptions.Singleline))
    if(Regex.IsMatch(block.Groups[2].Value,"\"(?i:MostRecent)\"\\s*\"1\""))return AccountIdFromSteamId64(block.Groups[1].Value);
  }catch{}
  return null;
 }

 /// <summary>
 /// The Steam account to use. ActiveUser is only filled while Steam runs, but writing requires
 /// Steam to be closed, so fall back to the last signed-in account from loginusers.vdf.
 /// </summary>
 public static string ActiveSteamAccount(string steamRoot){
  string active=null;
  try{active=Convert.ToString(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess","ActiveUser",null));}catch{}
  if(!string.IsNullOrEmpty(active)&&active!="0")return active;
  return MostRecentSteamAccount(steamRoot);
 }

 public static List<Installation> Discover(){
  string steam=FindSteamRoot();
  return Discover(steam,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),ActiveSteamAccount(steam));
 }
 public static List<Installation> Discover(string steam,string local){return Discover(steam,local,steam==null?null:MostRecentSteamAccount(steam));}
 public static List<Installation> Discover(string steam,string local,string activeAccount){
  var found=new List<Installation>();var libraries=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  if(!string.IsNullOrEmpty(steam)&&Directory.Exists(steam)){
   libraries.Add(steam);string v=Path.Combine(steam,"steamapps","libraryfolders.vdf");
   if(File.Exists(v))foreach(Match m in Regex.Matches(File.ReadAllText(v),"\"path\"\\s*\"([^\"]+)\""))libraries.Add(m.Groups[1].Value.Replace("\\\\","\\"));
   foreach(string id in new[]{SteamApp2020,SteamApp2024}){
    var installs=new List<string>();
    foreach(var lib in libraries){
     string manifest=Path.Combine(lib,"steamapps","appmanifest_"+id+".acf");if(!File.Exists(manifest))continue;
     string dir=Vdf(File.ReadAllText(manifest),"installdir");
     if(dir!=null){string install=Path.Combine(lib,"steamapps","common",dir);if(Directory.Exists(install)&&!installs.Contains(install,StringComparer.OrdinalIgnoreCase))installs.Add(install);}
    }
    string users=Path.Combine(steam,"userdata");if(!Directory.Exists(users))continue;
    foreach(string user in Directory.GetDirectories(users)){
     string root=Path.Combine(user,id);if(!Directory.Exists(Path.Combine(root,"remote")))continue;
     var s=new Installation{Year=id==SteamApp2020?"2020":"2024",Edition="Steam",Root=Path.GetFullPath(root),Account=Path.GetFileName(user),InstallPath=installs.FirstOrDefault(),Active=!string.IsNullOrEmpty(activeAccount)&&Path.GetFileName(user)==activeAccount};
     foreach(string f in Directory.GetFiles(Path.Combine(root,"remote"),"inputprofile_*")){
      if(!Regex.IsMatch(Path.GetFileName(f),@"^inputprofile_(?:inputprofile_)?[0-9]+$"))continue;
      try{s.Profiles.Add(Profile.Read(f));}
      catch(Exception ex){if(!(ex is InvalidDataException||ex is IOException||ex is System.Xml.XmlException||ex is InvalidOperationException||ex is UnauthorizedAccessException))throw;s.Rejected++;s.RejectedFiles.Add(Path.GetFileName(f));}
     }
     found.Add(s);
    }
   }
  }
  if(!string.IsNullOrEmpty(local))foreach(string year in new[]{"2020","2024"}){
   string family=year=="2020"?"Microsoft.FlightSimulator_8wekyb3d8bbwe":"Microsoft.Limitless_8wekyb3d8bbwe";string root=Path.Combine(local,"Packages",family,"SystemAppData","wgs");if(!Directory.Exists(root))continue;
   var s=new Installation{Year=year,Edition="Microsoft Store / WGS",Root=root,Account="current-windows-user",Active=true};
   foreach(string f in SafeFiles(root)){
    if(Path.GetFileName(f)=="containers.index"||Path.GetFileName(f).StartsWith("container."))continue;
    try{s.Profiles.Add(Profile.Read(f));}catch(InvalidDataException){}catch(System.Xml.XmlException){}catch(InvalidOperationException){}catch(ArgumentException){}catch(UnauthorizedAccessException){s.Rejected++;s.RejectedFiles.Add(Path.GetFileName(f));}catch(IOException){s.Rejected++;s.RejectedFiles.Add(Path.GetFileName(f));}
   }
   found.Add(s);
  }
  return found;
 }
 public static IEnumerable<string> SafeFiles(string root){
  CheckPath(root);foreach(string f in Directory.GetFiles(root)){CheckPath(f);yield return f;}foreach(string d in Directory.GetDirectories(root))foreach(string f in SafeFiles(d))yield return f;
 }
 public static void CheckPath(string path){var p=Path.GetFullPath(path);while(!string.IsNullOrEmpty(p)){if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Ссылки и перенаправленные каталоги не поддерживаются: "+p);p=Path.GetDirectoryName(p);}}
 public static string Norm(string s){return Regex.Replace((s??"").ToUpperInvariant(),@"[^\p{L}\p{N}]","");}
 static long Product(Profile p){string s=(string)p.Device.Attribute("ProductID")??"";long n;return s.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?(long.TryParse(s.Substring(2),System.Globalization.NumberStyles.HexNumber,null,out n)?n:-1):(long.TryParse(s,out n)?n:-1);}
 public static string Device(Profile p){return (string)p.Device.Attribute("DeviceName")??"";}
 static bool SameDevice(Profile a,Profile b){return Product(a)>=0&&Product(a)==Product(b)&&Norm(Device(a))==Norm(Device(b));}

 public static List<Profile> CompatibleSources(Installation source,Profile target){return CompatibleSources(source,target,null);}
 public static List<Profile> CompatibleSources(Installation source,Profile target,ActionCatalog catalog){
  var compatible=new List<Profile>();
  foreach(var candidate in source.Profiles.Where(s=>SameDevice(s,target))){
   try{var preview=Engine.Analyze(candidate,target,true,catalog);if(preview.Copied>0||preview.Axes>0)compatible.Add(candidate);}catch(InvalidDataException){}
  }
  return compatible;
 }

 /// <summary>2020 profiles whose name matches the 2024 profile name ("R-66" matches "T.A320 Pilot R-66").</summary>
 public static List<Profile> NameMatches(List<Profile> candidates,Profile target){
  var exact=candidates.Where(s=>Norm(s.Name)==Norm(target.Name)).ToList();
  if(exact.Count==0&&Norm(target.Name).Length>=3)exact=candidates.Where(s=>Norm(s.Name).EndsWith(Norm(target.Name),StringComparison.Ordinal)).ToList();
  return exact;
 }

 public static AutomaticPlan Build(List<Installation> stores){return Build(stores,new Dictionary<string,string>());}
 public static AutomaticPlan Build(List<Installation> stores,Dictionary<string,string> choices){return Build(stores,choices,null);}
 /// <param name="choices">2024 profile path → chosen 2020 profile path, or "" to leave that 2024 profile unchanged.</param>
 /// <param name="skips">2024 profile path → action names not to transfer into it.</param>
 public static AutomaticPlan Build(List<Installation> stores,Dictionary<string,string> choices,Dictionary<string,HashSet<string>> skips){
  if(choices==null)choices=new Dictionary<string,string>();
  if(skips==null)skips=new Dictionary<string,HashSet<string>>();
  var a=new AutomaticPlan{Stores=stores};var sources=stores.Where(s=>s.Year=="2020").ToList();var targets=stores.Where(s=>s.Year=="2024").ToList();
  var pairs=(from sourceItem in sources from targetItem in targets where sourceItem.Edition!="Steam"||targetItem.Edition!="Steam"||sourceItem.Account==targetItem.Account select new{Source=sourceItem,Target=targetItem}).ToList();
  var activePairs=pairs.Where(pair=>pair.Source.Active&&pair.Target.Active).ToList();if(activePairs.Count==1)pairs=activePairs;
  if(pairs.Count!=1){
   if(pairs.Count==0){
    if(sources.Count==0)a.Issues.Add("Не найдены профили управления MSFS 2020. Запустите MSFS 2020 хотя бы один раз под нужной учётной записью.");
    else if(targets.Count==0)a.Issues.Add("Не найдены профили управления MSFS 2024. Запустите MSFS 2024, откройте Параметры → Управление, сохраните профиль для своего устройства и закройте игру.");
    else a.Issues.Add("MSFS 2020 и MSFS 2024 найдены под разными учётными записями Steam. Запустите обе игры под одной учётной записью.");
   }else a.Issues.Add("Найдено несколько аккаунтов Steam с профилями обеих игр. Войдите в Steam под нужным аккаунтом, закройте Steam и повторите проверку.");
   return a;
  }
  var source=pairs[0].Source;var target=pairs[0].Target;a.Stores=new List<Installation>{source,target};
  if(source.Rejected+target.Rejected>0)a.Notices.Add("Не удалось прочитать файлов профилей: "+(source.Rejected+target.Rejected)+". Они пропущены и не изменяются.");
  a.Catalog=ActionCatalog.For(target.Profiles);
  bool alreadyCurrent=false;
  foreach(var t in target.Profiles){
   if(t.Xml.Root.Element("FriendlyName")==null){a.Notices.Add("Один профиль MSFS 2024 оставлен без изменений: его формат не содержит имени.");continue;}
   if(string.Equals((string)t.Xml.Root.Element("FriendlyName").Attribute("Locked"),"true",StringComparison.OrdinalIgnoreCase))continue;
   var candidates=CompatibleSources(source,t,a.Catalog);
   if(candidates.Count==0){a.Notices.Add("Профиль «"+t.Name+"» ("+Device(t)+"): в MSFS 2020 нет профиля этого устройства с совместимыми назначениями.");continue;}
   // Every 2024 profile gets its own row, so the user can always leave any of them unchanged (FB-001).
   var choice=new ProfileChoice{Target=t,Candidates=candidates};a.Choices.Add(choice);
   string chosen;bool hasChoice=choices.TryGetValue(t.Path,out chosen);
   HashSet<string> skip;skips.TryGetValue(t.Path,out skip);
   if(hasChoice&&chosen==""){choice.ChosenPath="";a.Notices.Add("Профиль «"+t.Name+"» оставлен без изменений по вашему выбору.");continue;}
   Profile pick=null;bool automatic=false;
   if(hasChoice)pick=candidates.FirstOrDefault(c=>string.Equals(c.Path,chosen,StringComparison.OrdinalIgnoreCase));
   if(pick==null){var byName=NameMatches(candidates,t);if(byName.Count==1)pick=byName[0];else if(candidates.Count==1){pick=candidates[0];automatic=true;}}
   if(pick==null){a.Notices.Add("Профиль «"+t.Name+"» ("+Device(t)+"): подходит несколько профилей MSFS 2020 — выберите нужный в списке.");continue;}
   try{
    var p=Engine.Analyze(pick,t,true,a.Catalog,skip);
    choice.Replaced=p.Replaced;
    // A single source chosen only because it is the only one must not silently replace the user's own 2024 bindings.
    if(automatic&&p.Replaced>0){a.Notices.Add("В профиле «"+t.Name+"» уже есть свои назначения ("+p.Replaced+" будут заменены). Выберите в списке, переносить ли в него.");continue;}
    choice.ChosenPath=pick.Path;
    var friendly=p.Output.Root.Element("FriendlyName");friendly.ReplaceWith(new XElement(t.Xml.Root.Element("FriendlyName")));p.OutputName=t.Name;
    if((p.Copied>0||p.Axes>0)&&!Engine.SameContent(p.Output,t.Xml))a.Changes.Add(p);
    else if(p.Copied>0||p.Axes>0){alreadyCurrent=true;a.Notices.Add("Профиль «"+t.Name+"» уже содержит эти настройки.");}
    else a.Notices.Add("Профиль «"+t.Name+"» оставлен без изменений: совместимых настроек нет.");
   }catch(InvalidDataException){a.Notices.Add("Профиль «"+t.Name+"» оставлен без изменений: устройство нельзя сопоставить безопасно.");}
  }
  // Devices that exist in 2020 but have no saved 2024 profile cannot be written: the game must create the profile first.
  foreach(var group in source.Profiles.GroupBy(p=>Product(p)+"|"+Norm(Device(p)))){
   var sample=group.First();
   if(target.Profiles.Any(t=>SameDevice(t,sample)))continue;
   if(!group.Any(p=>p.Device.Descendants("Action").Any(x=>x.Elements("Primary").Any()||x.Elements("Secondary").Any())))continue;
   a.MissingDevices.Add(Device(sample));
  }
  if(a.Changes.Count==0&&a.Issues.Count==0){
   if(alreadyCurrent)a.Issues.Add("Все совместимые настройки уже перенесены. Повторная запись не требуется.");
   else if(a.Choices.Any(c=>c.ChosenPath==null))a.Issues.Add("Выберите, из какого профиля MSFS 2020 переносить настройки, и нажмите «Проверить снова».");
   else a.Issues.Add("Сначала один раз сохраните профиль управления для своего устройства в MSFS 2024 (Параметры → Управление), закройте игру и повторите проверку.");
  }
  return a;
 }

 public static void RequireClosed(){RequireClosed(null);}
 public static void RequireClosed(IEnumerable<Installation> stores){
  bool steam=stores==null||stores.Any(s=>s.Edition=="Steam");
  var open=new List<string>();
  foreach(var p in Process.GetProcesses()){using(p){string n;try{n=p.ProcessName;}catch{continue;}
   if(n.StartsWith("FlightSimulator",StringComparison.OrdinalIgnoreCase)){if(!open.Contains("MSFS"))open.Add("MSFS");}
   else if(steam&&(n.Equals("steam",StringComparison.OrdinalIgnoreCase)||n.Equals("steamwebhelper",StringComparison.OrdinalIgnoreCase))){if(!open.Contains("Steam"))open.Add("Steam");}
  }}
  if(open.Count>0)throw new AppsOpenException("Сейчас запущены: "+string.Join(", ",open)+". Полностью закройте "+(steam?"Steam, MSFS 2020 и MSFS 2024":"MSFS 2020 и MSFS 2024")+" и повторите действие. / Close "+string.Join(" and ",open)+" completely and try again.");
 }

 /// <summary>Full local report for --plan-report: names of profiles and what would change. Contains no account ids or paths.</summary>
 static bool IsAxisFlag(string flag){int f;return int.TryParse(flag,out f)&&(f&4)!=0;}
 public static string DetailedReport(AutomaticPlan a){
  var b=new System.Text.StringBuilder();
  b.AppendLine("Flight Bridge "+BuildInfo.Version+" plan report, "+DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
  foreach(var s in a.Stores)b.AppendLine("Store: MSFS "+s.Year+" / "+s.Edition+" / profiles="+s.Profiles.Count+" / unreadable="+s.Rejected+(s.Active?" / active":""));
  b.AppendLine("Ready: "+a.Ready+"; catalog actions: "+(a.Catalog==null?0:a.Catalog.Count));
  foreach(var i in a.Issues)b.AppendLine("ISSUE: "+i);
  foreach(var p in a.Changes){
   b.AppendLine("CHANGE: \""+p.Source.Name+"\" ("+Device(p.Source)+") -> \""+p.Target.Name+"\" ("+Device(p.Target)+"): bindings="+p.Copied+", axes="+p.Axes+", added actions="+p.Added+", other context="+p.Relocated+", skipped="+p.Skipped.Count);
   if(p.Replaced>0)b.AppendLine("   replaces own MSFS 2024 bindings ("+p.Replaced+"): "+string.Join(", ",p.ReplacedActions));
   foreach(var c in p.Conflicts)b.AppendLine("   conflict in "+c.Context+" (KEY "+c.Keys+"): "+string.Join(", ",c.Actions)+"; transferred: "+string.Join(", ",c.Transferred));
   // MSFS 2020 button flags other than 2 (1, 258, ...) are not carried over: the MSFS 2024 flag is kept. Listed for checking in the game.
   foreach(var x in p.Source.Device.Descendants("Action").Where(x=>(x.Elements("Primary").Any()||x.Elements("Secondary").Any())&&((string)x.Attribute("Flag")??"2")!="2"&&!IsAxisFlag((string)x.Attribute("Flag"))))b.AppendLine("   2020 flag "+(string)x.Attribute("Flag")+": "+(string)x.Attribute("ActionName"));
   foreach(var x in p.Skipped.Take(60))b.AppendLine("   skipped: "+x);
   foreach(var w in p.Warnings.Take(20))b.AppendLine("   warning: "+w);
  }
  foreach(var c in a.Choices)b.AppendLine("CHOICE for \""+c.Target.Name+"\": "+(c.ChosenPath==null?"not chosen":c.ChosenPath==""?"do not transfer":"\""+c.Candidates.First(x=>x.Path==c.ChosenPath).Name+"\"")+"; candidates: "+string.Join(" | ",c.Candidates.Select(x=>x.Name)));
  foreach(var m in a.MissingDevices)b.AppendLine("NO 2024 PROFILE: "+m);
  foreach(var n in a.Notices)b.AppendLine("NOTE: "+n);
  return b.ToString();
 }
 public static string RedactedReport(AutomaticPlan a){return "Flight Bridge "+BuildInfo.Version+"\r\n"+string.Join("\r\n",a.Stores.Select(s=>s.Year+"; "+s.Edition+"; profiles="+s.Profiles.Count+"; unreadable="+s.Rejected+"; install="+(s.InstallPath!=null)))+"\r\nPlans="+a.Changes.Count+"; skipped="+a.Notices.Count+"; blockers="+a.Issues.Count+"\r\nNo user names, paths, device GUIDs or profile names included.";}
}
}
