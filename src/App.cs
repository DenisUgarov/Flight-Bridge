using System;
using System.IO;
using System.Linq;
namespace FSMigrator {
public static class App {
 static string Arg(string[] args,string name){var a=args.FirstOrDefault(x=>x.StartsWith(name,StringComparison.OrdinalIgnoreCase));if(a==null)return null;return a.Length>name.Length&&a[name.Length]=='='?a.Substring(name.Length+1).Trim('"'):"";}
 static string DefaultFolder(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Flight Bridge");}

 /// <summary>
 /// Command-line modes for checking without changing anything:
 ///  --plan-report[=file]       write what a transfer would do (default: Documents\Flight Bridge\plan-report.txt)
 ///  --export-preview[=folder]  also write the would-be MSFS 2024 profiles into a folder; game files are not touched
 /// </summary>
 public static int RunCommandLine(string[] args){
  string report=Arg(args,"--plan-report"),preview=Arg(args,"--export-preview");
  if(report==null&&preview==null)return -1;
  var plan=AutoMigration.Build(AutoMigration.Discover());
  string text=AutoMigration.DetailedReport(plan);
  if(preview!=null){
   string folder=preview==""?Path.Combine(DefaultFolder(),"preview-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")):preview;Directory.CreateDirectory(folder);
   for(int i=0;i<plan.Changes.Count;i++){var p=plan.Changes[i];string name=(i+1)+"-"+string.Concat(p.Target.Name.Split(Path.GetInvalidFileNameChars()))+".xml";File.WriteAllText(Path.Combine(folder,name),Profile.FormatFragment(p.Output),new System.Text.UTF8Encoding(false));File.WriteAllText(Path.Combine(folder,(i+1)+"-before.xml"),Profile.FormatFragment(p.Target.Xml),new System.Text.UTF8Encoding(false));}
   File.WriteAllText(Path.Combine(folder,"plan-report.txt"),text);
  }
  if(report!=null){string file=report==""?Path.Combine(DefaultFolder(),"plan-report.txt"):report;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));File.WriteAllText(file,text);}
  return plan.Ready?0:2;
 }

 [STAThread] public static int Main(string[] args){
  try{int code=RunCommandLine(args);if(code>=0)return code;}catch(Exception ex){try{Directory.CreateDirectory(DefaultFolder());File.WriteAllText(Path.Combine(DefaultFolder(),"plan-report-error.txt"),ex.ToString());}catch{}return 1;}
  string language=Arg(args,"--lang");
  try{AutomaticApp.Run(args.Contains("--render"),language);}catch(Exception ex){var selected=AppLocalization.Resolve(language??System.Globalization.CultureInfo.CurrentUICulture.Name);System.Windows.MessageBox.Show(selected["OperationFailed"]+"\n\n"+ex.Message,"Flight Bridge");}
  return 0;
 }
}
}
