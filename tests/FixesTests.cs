using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using FSMigrator;

// Regression tests for the 0.5.2 fixes. Each scenario failed on 0.5.1.
class FixesTests {
 static int count;
 static void Check(bool value,string message){if(!value)throw new Exception(message);count++;Console.WriteLine("PASS "+message);}
 static int Main(){try{Run();Run053();Console.WriteLine(count+" fix checks passed");return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}

 const string Source2020="<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Version Num=\"1238\"/>\n<FriendlyName PlatformAvailability=\"1\">T-Rudder Vision Jet</FriendlyName>\n<Device DeviceName=\"T-Rudder\" GUID=\"{1}\" ProductID=\"46713\">\n\t<Axes>\n\t\t<Axis AxisName=\"Z\" AxisSensitivy=\"-50\" AxisDeadZone=\"9\"/>\n\t</Axes>\n\t<Context ContextName=\"PLANE\">\n\t\t<Action ActionName=\"KEY_AXIS_RUDDER_SET\" Flag=\"4\">\n\t\t\t<Primary>\n\t\t\t\t<KEY Information=\"Joystick L-Axis Z \">1058</KEY>\n\t\t\t</Primary>\n\t\t</Action>\n\t\t<Action ActionName=\"KEY_PARKING_BRAKES\" Flag=\"2\">\n\t\t\t<Primary>\n\t\t\t\t<KEY Information=\"Joystick Button 1\">0</KEY>\n\t\t\t</Primary>\n\t\t</Action>\n\t</Context>\n</Device>\n";
 // A real MSFS 2024 rudder profile saved without any actions.
 const string Empty2024="<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Version Num=\"-1\"/>\n<FriendlyName PlatformAvailability=\"1\" Locked=\"false\">Vision Jet</FriendlyName>\n<Device DeviceName=\"T-Rudder\" GUID=\"{2}\" ProductID=\"46713\" CompositeID=\"0\" HWVer=\"1.0.0.0\">\n\t<Axes>\n\t\t<Axis AxisName=\"Z\" AxisSensitivy=\"0\" AxisSensitivyMinus=\"0\" AxisNeutral=\"0\" AxisDeadZone=\"0\" AxisOutDeadZone=\"0\" AxisResponseRate=\"-1\"/>\n\t</Axes>\n</Device>\n\n";
 // An MSFS 2024 profile that lists the axis action unbound, with the button flag 2.
 const string Listed2024="<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Version Num=\"-1\"/>\n<FriendlyName PlatformAvailability=\"1\" Locked=\"false\">Vision Jet</FriendlyName>\n<Device DeviceName=\"T-Rudder\" GUID=\"{2}\" ProductID=\"46713\">\n\t<Axes>\n\t\t<Axis AxisName=\"Z\" AxisSensitivy=\"0\"/>\n\t</Axes>\n\t<Context ContextName=\"BASIC_CONTROL\">\n\t\t<Action ActionName=\"KEY_AXIS_RUDDER_SET\" ValueEvent=\"0.000000\" Delay=\"0.000000\" Flag=\"2\"/>\n\t\t<Action ActionName=\"KEY_PARKING_BRAKES\" ValueEvent=\"0.000000\" Delay=\"0.000000\" Flag=\"8194\"/>\n\t</Context>\n</Device>\n\n";

 static string Dir(){string d=Path.Combine(Path.GetTempPath(),"FlightBridge-fix-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(d);return d;}
 static string Steam(string root,string[] accounts,string p2020,string p2024){
  string steam=Path.Combine(root,"steam");Directory.CreateDirectory(Path.Combine(steam,"steamapps","common","g"));
  foreach(string id in new[]{"1250410","2537590"}){
   File.WriteAllText(Path.Combine(steam,"steamapps","appmanifest_"+id+".acf"),"\"installdir\" \"g\"");
   foreach(var acc in accounts){string remote=Path.Combine(steam,"userdata",acc,id,"remote");Directory.CreateDirectory(remote);
    File.WriteAllText(Path.Combine(remote,"inputprofile_1"),id=="1250410"?p2020:p2024);
    File.WriteAllText(Path.Combine(steam,"userdata",acc,id,"remotecache.vdf"),"\"inputprofile_1\" { }");}
  }
  return steam;
 }
 static string Migrate(string steam,string backups){var plan=AutoMigration.Build(AutoMigration.Discover(steam,null));if(!plan.Ready)throw new Exception("not ready: "+string.Join("; ",plan.Issues));return MigrationTransaction.Execute(plan,backups,()=>{},null);}


 // ---- 0.5.3 audit fixtures: several profiles per game ----
 const string AH="<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Version Num=\"1\"/>\n";
 static string A2020(string name,string actions){return AH+"<FriendlyName PlatformAvailability=\"1\">"+name+"</FriendlyName>\n<Device DeviceName=\"T-Rudder\" GUID=\"{1}\" ProductID=\"46713\">\n<Context ContextName=\"PLANE\">\n"+actions+"</Context>\n</Device>\n";}
 static string A2024(string name,string actions){return AH+"<FriendlyName PlatformAvailability=\"1\" Locked=\"false\">"+name+"</FriendlyName>\n<Device DeviceName=\"T-Rudder\" GUID=\"{2}\" ProductID=\"46713\">\n<Context ContextName=\"BASIC_CONTROL\">\n"+actions+"</Context>\n</Device>\n";}
 static string ABound(string action,string flag,string key){return "<Action ActionName=\""+action+"\" Flag=\""+flag+"\"><Primary><KEY Information=\"x\">"+key+"</KEY></Primary></Action>\n";}
 static string AUnbound(string action,string flag){return "<Action ActionName=\""+action+"\" ValueEvent=\"0.000000\" Delay=\"0.000000\" Flag=\""+flag+"\"/>\n";}
 static string ASteam(Dictionary<string,string> f2020,Dictionary<string,string> f2024){
  string steam=Path.Combine(Dir(),"steam");Directory.CreateDirectory(Path.Combine(steam,"steamapps","common","g"));
  foreach(var pair in new[]{new{Id="1250410",F=f2020},new{Id="2537590",F=f2024}}){
   File.WriteAllText(Path.Combine(steam,"steamapps","appmanifest_"+pair.Id+".acf"),"\"installdir\" \"g\"");
   string remote=Path.Combine(steam,"userdata","1",pair.Id,"remote");Directory.CreateDirectory(remote);
   foreach(var f in pair.F)File.WriteAllText(Path.Combine(remote,f.Key),f.Value);
   File.WriteAllText(Path.Combine(steam,"userdata","1",pair.Id,"remotecache.vdf"),string.Join("\n",pair.F.Keys.Select(k=>"\""+k+"\" { }")));
  }
  return steam;
 }
 static Dictionary<string,string> Files(params string[] contents){var d=new Dictionary<string,string>();for(int i=0;i<contents.Length;i++)d["inputprofile_"+(i+1)]=contents[i];return d;}

 static void Run053(){
  // FB-001: one 2020 source, two 2024 targets; the one with its own binding is not overwritten without a choice.
  {string steam=ASteam(Files(A2020("T-Rudder Vision Jet",ABound("KEY_AXIS_RUDDER_SET","4","1058"))),Files(A2024("Vision Jet",AUnbound("KEY_AXIS_RUDDER_SET","2")),A2024("A320",ABound("KEY_AXIS_RUDDER_SET","4","999"))));
   var plan=AutoMigration.Build(AutoMigration.Discover(steam,null));
   Check(plan.Choices.Count==2,"FB-001: every 2024 profile gets its own choice row");
   Check(plan.Changes.Count==1&&plan.Changes[0].Target.Name=="Vision Jet","FB-001: profile with own bindings is not overwritten automatically");
   var a320=plan.Choices.Single(c=>c.Target.Name=="A320");
   Check(a320.ChosenPath==null&&a320.Replaced==1,"FB-001: own bindings reported, explicit choice required");
   var chosen=AutoMigration.Build(AutoMigration.Discover(steam,null),new Dictionary<string,string>{{a320.Target.Path,a320.Candidates[0].Path}});
   Check(chosen.Changes.Count==2&&chosen.Changes.Single(c=>c.Target.Name=="A320").Replaced==1,"FB-001: explicit choice transfers and counts replaced bindings");
   var vj=plan.Choices.Single(c=>c.Target.Name=="Vision Jet");
   var none=AutoMigration.Build(AutoMigration.Discover(steam,null),new Dictionary<string,string>{{vj.Target.Path,""}});
   Check(none.Changes.Count==0,"FB-001: any target can be left unchanged");}
  // FB-002: conflicts are structured and a command can be skipped.
  {string steam=ASteam(Files(A2020("T-Rudder X",ABound("KEY_AXIS_RUDDER_SET","4","1058"))),Files(A2024("X",AUnbound("KEY_AXIS_RUDDER_SET","2")+ABound("KEY_ALT_ACTION","4","1058"))));
   var plan=AutoMigration.Build(AutoMigration.Discover(steam,null));var c=plan.Changes.Single();
   Check(c.Conflicts.Count==1&&c.Conflicts[0].Transferred.SequenceEqual(new[]{"KEY_AXIS_RUDDER_SET"})&&c.Conflicts[0].Actions.Count==2,"FB-002: conflict reported with the transferred command");
   var skip=AutoMigration.Build(AutoMigration.Discover(steam,null),null,new Dictionary<string,HashSet<string>>{{c.Target.Path,new HashSet<string>{"KEY_AXIS_RUDDER_SET"}}});
   Check(skip.Changes.Count==0&&skip.Notices.Any(),"FB-002: skipped command is not transferred");}
  // FB-003: what is written must equal what was confirmed.
  {string steam=ASteam(Files(A2020("T-Rudder X",ABound("KEY_AXIS_RUDDER_SET","4","1058"))),Files(A2024("X",AUnbound("KEY_AXIS_RUDDER_SET","2"))));
   var shown=AutoMigration.Build(AutoMigration.Discover(steam,null));var approval=PlanApproval.Of(shown);
   Check(approval.Difference(AutoMigration.Build(AutoMigration.Discover(steam,null)))==null,"FB-003: unchanged files pass the approval check");
   File.WriteAllText(shown.Changes[0].Source.Path,A2020("T-Rudder X",ABound("KEY_AXIS_RUDDER_SET","4","1042")));
   Check(approval.Difference(AutoMigration.Build(AutoMigration.Discover(steam,null)))!=null,"FB-003: edited 2020 source after confirmation is refused");
   var shown2=AutoMigration.Build(AutoMigration.Discover(steam,null));var approval2=PlanApproval.Of(shown2);
   File.WriteAllText(shown2.Changes[0].Target.Path,A2024("X",AUnbound("KEY_AXIS_RUDDER_SET","2")+"<!-- synced -->"));
   Check(approval2.Difference(AutoMigration.Build(AutoMigration.Discover(steam,null)))!=null,"FB-003: edited 2024 target after confirmation is refused");}
  // FB-004 / FB-006: legacy journal detection and undetected stores.
  {string steam=ASteam(Files(A2020("T-Rudder X",ABound("KEY_AXIS_RUDDER_SET","4","1058"))),Files(A2024("X",AUnbound("KEY_AXIS_RUDDER_SET","2"))));
   var stores=AutoMigration.Discover(steam,null);string m=MigrationTransaction.Execute(AutoMigration.Build(stores),Path.Combine(Dir(),"b"),()=>{},null);
   Check(!MigrationTransaction.NeedsLegacyRepair(m),"FB-004: 0.5.2+ journal is not treated as legacy");
   Check(MigrationTransaction.UndetectedRoots(m,stores).Count==0&&MigrationTransaction.UndetectedRoots(m,new Installation[0]).Count==1,"FB-006: undetected 2024 store is reported for confirmation");
   var j=XDocument.Load(m);j.Root.Attribute("AppVersion").Remove();j.Save(m);
   Check(MigrationTransaction.NeedsLegacyRepair(m),"FB-004: 0.5.0 journal still detected");}
  // Update channel: a stable user is not offered a pre-release.
  {string json="[{\"tag_name\":\"v9.0.0\",\"draft\":false,\"prerelease\":true,\"assets\":[{\"name\":\"FlightBridge-Setup.exe\",\"browser_download_url\":\"https://github.com/DenisUgarov/Flight-Bridge/releases/download/v9.0.0/FlightBridge-Setup.exe\"},{\"name\":\"SHA256.txt\",\"browser_download_url\":\"https://github.com/DenisUgarov/Flight-Bridge/releases/download/v9.0.0/SHA256.txt\"}]}]";
   Check(Updater.Newest(json,false)==null&&Updater.Newest(json,true)!=null,"stable channel ignores pre-releases, beta channel offers them");}
 }
 static void Run(){
  // 1. An empty 2024 profile gets the missing actions in their MSFS 2024 contexts.
  {string d=Dir();File.WriteAllText(Path.Combine(d,"s"),Source2020);File.WriteAllText(Path.Combine(d,"t"),Empty2024);
   var s=Profile.Read(Path.Combine(d,"s"));var t=Profile.Read(Path.Combine(d,"t"));
   Check(Engine.Analyze(s,t,true).Copied==0,"without catalog nothing can be added (0.5.1 behaviour)");
   var catalog=ActionCatalog.For(new Profile[0]);
   Check(catalog.Count>1000,"embedded MSFS 2024 catalog loaded");
   var p=Engine.Analyze(s,t,true,catalog);
   Check(p.Copied==2&&p.Added==2,"rudder axis and parking brake added to empty 2024 profile");
   var rudder=p.Output.Descendants("Action").Single(a=>(string)a.Attribute("ActionName")=="KEY_AXIS_RUDDER_SET");
   Check((string)rudder.Parent.Attribute("ContextName")=="BASIC_CONTROL","rudder placed in the MSFS 2024 context");
   Check((string)rudder.Attribute("Flag")=="4","added rudder carries the axis flag");
   Check(rudder.Descendants("KEY").Single().Value=="1058","rudder binding copied");
   string written=Path.Combine(d,"out");t.Save(p.Output,written);var reread=Profile.Read(written);
   Check(Engine.SameContent(reread.Xml,p.Output),"written profile reads back identically");
   Check(File.ReadAllText(written).Contains("\t\t<Action ActionName=\"KEY_AXIS_RUDDER_SET\"")&&!File.ReadAllText(written).Contains(" />")&&!File.ReadAllText(written).Contains("\r"),"written in the game's own format");}
  // 2. Unbound 2024 axis action with button flag 2 becomes an axis; native button flags stay.
  {string d=Dir();File.WriteAllText(Path.Combine(d,"s"),Source2020);File.WriteAllText(Path.Combine(d,"t"),Listed2024);
   var p=Engine.Analyze(Profile.Read(Path.Combine(d,"s")),Profile.Read(Path.Combine(d,"t")),true,ActionCatalog.For(new Profile[0]));
   Check((string)p.Output.Descendants("Action").Single(a=>(string)a.Attribute("ActionName")=="KEY_AXIS_RUDDER_SET").Attribute("Flag")=="4","axis flag fixed on an existing 2024 action");
   Check((string)p.Output.Descendants("Action").Single(a=>(string)a.Attribute("ActionName")=="KEY_PARKING_BRAKES").Attribute("Flag")=="8194","native 2024 button flag preserved");
   Check(Engine.FlagFor(132,4100)==4100&&Engine.FlagFor(2,4)==2&&Engine.FlagFor(4,2)==4,"flag rule");}
  // 3. Format roundtrip: an unchanged profile is written byte for byte.
  {var doc=new XDocument(new XElement("ProfileFragment"));string d=Dir();File.WriteAllText(Path.Combine(d,"t"),Empty2024);var t=Profile.Read(Path.Combine(d,"t"));
   Check(Profile.FormatFragment(t.Xml)==Empty2024,"unchanged MSFS 2024 profile is reproduced byte for byte");}
  // 4. Two Steam accounts: with Steam closed (ActiveUser=0) loginusers.vdf picks the account.
  {string root=Dir();string steam=Steam(root,new[]{"111","222"},Source2020,Listed2024);
   Check(!AutoMigration.Build(AutoMigration.Discover(steam,null,null)).Ready,"two accounts without a hint are not guessed");
   Directory.CreateDirectory(Path.Combine(steam,"config"));
   ulong id222=AutoMigration.SteamId64Base+222;
   File.WriteAllText(Path.Combine(steam,"config","loginusers.vdf"),"\"users\"\n{\n\t\""+(AutoMigration.SteamId64Base+111)+"\"\n\t{\n\t\t\"MostRecent\"\t\t\"0\"\n\t}\n\t\""+id222+"\"\n\t{\n\t\t\"AccountName\"\t\t\"x\"\n\t\t\"MostRecent\"\t\t\"1\"\n\t}\n}\n");
   Check(AutoMigration.MostRecentSteamAccount(steam)=="222","last signed-in Steam account read from loginusers.vdf");
   var plan=AutoMigration.Build(AutoMigration.Discover(steam,null));
   Check(plan.Ready&&plan.Stores.All(s=>s.Account=="222"),"two accounts with Steam closed: the last signed-in one is used");}
  // 5. Restore still works after MSFS 2020 data is gone.
  {string root=Dir();string steam=Steam(root,new[]{"1"},Source2020,Listed2024);string backups=Path.Combine(root,"b");
   string target=Path.Combine(steam,"userdata","1","2537590","remote","inputprofile_1");string before=Engine.Hash(target);
   string manifest=Migrate(steam,backups);Check(Engine.Hash(target)!=before,"transfer written");
   Directory.Delete(Path.Combine(steam,"userdata","1","1250410"),true);
   MigrationTransaction.CheckInstallation(manifest,AutoMigration.Discover(steam,null));
   MigrationTransaction.Restore(manifest,()=>{});
   Check(Engine.Hash(target)==before,"restore after MSFS 2020 was removed");}
  // 6. A damaged transaction.xml no longer blocks every future transfer.
  {string root=Dir();string steam=Steam(root,new[]{"1"},Source2020,Listed2024);string backups=Path.Combine(root,"b");
   Directory.CreateDirectory(Path.Combine(backups,"junk"));File.WriteAllText(Path.Combine(backups,"junk","transaction.xml"),"<broken");
   Check(File.Exists(Migrate(steam,backups)),"damaged journal from an old session is ignored");}
  // 7. One unreadable profile is skipped instead of blocking everything.
  {string root=Dir();string steam=Steam(root,new[]{"1"},Source2020,Listed2024);
   File.WriteAllText(Path.Combine(steam,"userdata","1","2537590","remote","inputprofile_9"),"garbage");
   var plan=AutoMigration.Build(AutoMigration.Discover(steam,null));
   Check(plan.Ready&&plan.Notices.Any(n=>n.Contains("Не удалось прочитать")),"unreadable profile reported, transfer still possible");}
  // 8. Several 2020 profiles for one 2024 profile: the user's choice is honoured.
  {string root=Dir();string steam=Steam(root,new[]{"1"},Source2020,Listed2024.Replace(">Vision Jet<",">My airplanes<"));
   File.WriteAllText(Path.Combine(steam,"userdata","1","1250410","remote","inputprofile_2"),Source2020.Replace("T-Rudder Vision Jet","T-Rudder Fenix"));
   var stores=AutoMigration.Discover(steam,null);var plan=AutoMigration.Build(stores);
   Check(!plan.Ready&&plan.Choices.Count==1&&plan.Choices[0].Candidates.Count==2&&plan.Choices[0].ChosenPath==null,"ambiguous 2024 profile offered as a choice");
   var choices=new Dictionary<string,string>{{plan.Choices[0].Target.Path,plan.Choices[0].Candidates[1].Path}};
   var chosen=AutoMigration.Build(AutoMigration.Discover(steam,null),choices);
   Check(chosen.Ready&&chosen.Changes.Single().Source.Path==plan.Choices[0].Candidates[1].Path,"chosen 2020 profile is used");
   var skip=AutoMigration.Build(AutoMigration.Discover(steam,null),new Dictionary<string,string>{{plan.Choices[0].Target.Path,""}});
   Check(!skip.Ready&&skip.Changes.Count==0,"'leave unchanged' choice writes nothing");}
  // 9. Devices with 2020 profiles but no 2024 profile are reported.
  {string root=Dir();string steam=Steam(root,new[]{"1"},Source2020,Listed2024);
   File.WriteAllText(Path.Combine(steam,"userdata","1","1250410","remote","inputprofile_3"),Source2020.Replace("T-Rudder","TCA Q-Eng").Replace("46713","1031"));
   Check(AutoMigration.Build(AutoMigration.Discover(steam,null)).MissingDevices.Contains("TCA Q-Eng"),"device without a 2024 profile reported");}
  // 10. Updater: version order, GitHub release JSON, SHA256.txt.
  {Check(Updater.CompareVersions("0.5.2","0.5.1")>0&&Updater.CompareVersions("v0.5.10","0.5.9")>0&&Updater.CompareVersions("0.6.0-beta.1","0.6.0")<0&&Updater.CompareVersions("0.5.2","v0.5.2")==0,"update versions compare correctly");
   string json="[{\"tag_name\":\"v0.5.3\",\"name\":\"Draft\",\"draft\":true,\"prerelease\":false,\"assets\":[]},"+
    "{\"tag_name\":\"v0.5.2\",\"name\":\"Flight Bridge 0.5.2\",\"draft\":false,\"prerelease\":true,\"body\":\"notes\",\"html_url\":\"https://github.com/DenisUgarov/Flight-Bridge/releases/tag/v0.5.2\",\"assets\":["+
    "{\"name\":\"FlightBridge-Setup.exe\",\"browser_download_url\":\"https://github.com/DenisUgarov/Flight-Bridge/releases/download/v0.5.2/FlightBridge-Setup.exe\"},"+
    "{\"name\":\"SHA256.txt\",\"browser_download_url\":\"https://github.com/DenisUgarov/Flight-Bridge/releases/download/v0.5.2/SHA256.txt\"}]},"+
    "{\"tag_name\":\"v0.9.0\",\"draft\":false,\"assets\":[{\"name\":\"FlightBridge-Setup.exe\",\"browser_download_url\":\"https://evil.example/FlightBridge-Setup.exe\"},{\"name\":\"SHA256.txt\",\"browser_download_url\":\"https://evil.example/SHA256.txt\"}]}]";
   var newest=Updater.Newest(json);
   Check(newest!=null&&newest.Version=="0.5.2"&&newest.Prerelease&&newest.SetupUrl.EndsWith("/v0.5.2/FlightBridge-Setup.exe"),"newest release skips drafts and foreign download hosts");
   string hash=new string('A',64);
   Check(Updater.ExpectedHash(hash+"  FlightBridge.exe\r\n"+hash.Replace('A','b')+"  FlightBridge-Setup.exe\r\n","FlightBridge-Setup.exe")==hash.Replace('A','B'),"installer hash read from SHA256.txt");}
 }
}
