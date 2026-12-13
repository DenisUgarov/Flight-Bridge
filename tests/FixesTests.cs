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
 static int Main(){try{Run();Console.WriteLine(count+" fix checks passed");return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}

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
