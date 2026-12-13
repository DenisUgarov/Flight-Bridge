using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace FSMigrator {
public sealed class CatalogEntry {
 public string Context, Flag, Delay, ValueEvent;
}

/// <summary>
/// Where every MSFS 2024 action lives (context) and its default Flag/Delay/ValueEvent.
/// Built first from full MSFS 2024 profiles already on this PC (they match the installed
/// game version), then completed from the catalog embedded in the program.
/// </summary>
public sealed class ActionCatalog {
 readonly Dictionary<string,CatalogEntry> entries=new Dictionary<string,CatalogEntry>(StringComparer.Ordinal);
 readonly HashSet<string> conflicting=new HashSet<string>(StringComparer.Ordinal);

 public int Count {get{return entries.Count-conflicting.Count;}}

 public bool TryGet(string action,out CatalogEntry entry){
  entry=null;
  if(string.IsNullOrEmpty(action)||conflicting.Contains(action))return false;
  return entries.TryGetValue(action,out entry);
 }

 void Add(string action,CatalogEntry entry,bool fromLocalProfile){
  if(string.IsNullOrEmpty(action)||string.IsNullOrEmpty(entry.Context))return;
  CatalogEntry known;
  if(!entries.TryGetValue(action,out known)){entries[action]=entry;return;}
  // The same action in two different contexts of local profiles: never guess.
  if(fromLocalProfile&&known.Context!=entry.Context)conflicting.Add(action);
 }

 static string Attr(XElement e,string key,string fallback){var value=(string)e.Attribute(key);return string.IsNullOrEmpty(value)?fallback:value;}

 public void AddProfile(Profile profile){
  if(profile==null)return;
  foreach(var context in profile.Device.Elements("Context")){
   string name=Attr(context,"ContextName","");
   foreach(var action in context.Elements("Action")){
    // Bound actions may carry user-specific flags; unbound ones carry the game default.
    if(action.Elements().Any())continue;
    Add(Attr(action,"ActionName",""),new CatalogEntry{Context=name,Flag=Attr(action,"Flag","2"),Delay=Attr(action,"Delay","0.000000"),ValueEvent=Attr(action,"ValueEvent","0.000000")},true);
   }
  }
 }

 public void AddEmbedded(){
  var assembly=Assembly.GetExecutingAssembly();
  using(var stream=assembly.GetManifestResourceStream("Catalog2024.xml")){
   if(stream==null)return;
   var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null};
   using(var reader=XmlReader.Create(stream,settings))AddCatalogDocument(XDocument.Load(reader));
  }
 }

 public void AddCatalogDocument(XDocument document){
  foreach(var a in document.Root.Elements("A"))
   Add(Attr(a,"n",""),new CatalogEntry{Context=Attr(a,"c",""),Flag=Attr(a,"f","2"),Delay=Attr(a,"d","0.000000"),ValueEvent=Attr(a,"v","0.000000")},false);
 }

 /// <summary>Catalog from local 2024 profiles first, then the embedded one.</summary>
 public static ActionCatalog For(IEnumerable<Profile> profiles2024){
  var catalog=new ActionCatalog();
  foreach(var profile in profiles2024??Enumerable.Empty<Profile>())catalog.AddProfile(profile);
  catalog.AddEmbedded();
  return catalog;
 }
}
}
