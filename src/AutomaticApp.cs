using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace FSMigrator {
public static class AutomaticApp {
 static bool render;
 static bool busy;
 static Window window;
 static StackPanel content;
 static StackPanel updateBar;
 static TextBlock status;
 static Button transfer;
 static AutomaticPlan plan;
 static List<Installation> stores;
 static string legacyRepair;
 static AppLanguage language;
 static ReleaseInfo update;
 static string backupRoot = MigrationTransaction.DefaultRoot;
 static string DataFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightBridge"); } }
 static string Preferences { get { return Path.Combine(DataFolder, "backup-root.txt"); } }
 static string LanguagePreference { get { return Path.Combine(DataFolder, "language.txt"); } }
 static string ChoicesFile { get { return Path.Combine(DataFolder, "choices.xml"); } }
 static string ChannelFile { get { return Path.Combine(DataFolder, "update-channel.txt"); } }
 static bool BetaChannel { get { try { if (File.Exists(ChannelFile)) return File.ReadAllText(ChannelFile).Trim() != "stable"; } catch { } return Updater.DefaultBeta; } }
 static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(105, 120, 139));
 static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(166, 54, 54));

 static string L(string key) { return language[key]; }
 static string F(string key, params object[] values) { return string.Format(L(key), values); }

 /// <summary>Plain-language text for any failure; never hides the real reason.</summary>
 static string ErrorText(Exception error) {
  while (error is AggregateException && error.InnerException != null) error = error.InnerException;
  string message = error.Message;
  if (message == "StateChanged" || message == "NoBackup" || message == "WrongInstall") return L(message);
  if (error is AppsOpenException) return message;
  if (language.Code == "ru") return message;
  return L("OperationFailed") + "\n" + message;
 }

 // ---------- look ----------
 static Brush Gradient(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2) { return new LinearGradientBrush(Color.FromRgb(r1, g1, b1), Color.FromRgb(r2, g2, b2), 90); }
 static ImageSource AppIcon() { using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FlightBridge.png")) { var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze(); return image; } }
 static TextBlock Text(string value, int size = 14, Brush color = null) { var block = new TextBlock { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) }; if (color != null) block.Foreground = color; return block; }
 static ControlTemplate ButtonTemplate() {
  var border = new FrameworkElementFactory(typeof(Border)); border.Name = "Chrome"; border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8)); border.SetValue(Border.BorderThicknessProperty, new Thickness(1)); border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(135, 143, 154))); border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) }); border.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
  var presenter = new FrameworkElementFactory(typeof(ContentPresenter)); presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center); presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center); presenter.SetBinding(ContentPresenter.ContentProperty, new Binding("Content") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) }); border.AppendChild(presenter);
  var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
  var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.84, "Chrome")); template.Triggers.Add(hover);
  var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42, "Chrome")); template.Triggers.Add(disabled);
  return template;
 }
 static Button MakeButton(string label, Action action, bool primary = false) {
  var button = new Button { Content = label, Padding = new Thickness(20, 11, 20, 11), Margin = new Thickness(0, 6, 10, 6), HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14, FontWeight = FontWeights.SemiBold, Template = ButtonTemplate(), Background = primary ? Gradient(56, 125, 226, 31, 83, 174) : Gradient(250, 251, 252, 211, 216, 223), Foreground = primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(42, 49, 58)) };
  if (action != null) button.Click += (s, e) => { try { action(); } catch (Exception ex) { ShowStatus(ErrorText(ex), true); } };
  return button;
 }
 static Border Card(UIElement child) { return new Border { Child = child, Background = Gradient(252, 253, 254, 228, 232, 237), BorderBrush = new SolidColorBrush(Color.FromRgb(174, 181, 190)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(20), Margin = new Thickness(0, 9, 0, 9), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.16, Color = Colors.Black } }; }
 static void ShowStatus(string message, bool error = false) { if (status == null) return; status.Text = message; status.Foreground = new SolidColorBrush(error ? Color.FromRgb(166, 54, 54) : Color.FromRgb(64, 91, 74)); }

 // ---------- start ----------
 public static void Run(bool renderOnly, string languageOverride = null) {
  render = renderOnly;
  string selected = null;
  try { if (File.Exists(LanguagePreference)) selected = File.ReadAllText(LanguagePreference).Trim(); else { string installed = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "language.txt"); if (File.Exists(installed)) selected = File.ReadAllText(installed).Trim(); } } catch { }
  language = AppLocalization.Resolve(!string.IsNullOrWhiteSpace(languageOverride) ? languageOverride : string.IsNullOrWhiteSpace(selected) ? System.Globalization.CultureInfo.CurrentUICulture.Name : selected);
  try { if (File.Exists(Preferences)) { string saved = File.ReadAllText(Preferences).Trim(); if (Path.IsPathRooted(saved)) backupRoot = saved; } } catch { }

  var app = new Application();
  content = new StackPanel { Margin = new Thickness(44, 18, 44, 32) };
  updateBar = new StackPanel();
  var page = new StackPanel(); page.Children.Add(updateBar); page.Children.Add(content);
  var shell = new Grid { Background = Gradient(239, 241, 244, 198, 204, 211) };
  shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
  var titleGrid = new Grid(); titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) }); titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
  var titleRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
  titleRow.Children.Add(new Image { Source = AppIcon(), Width = 28, Height = 28, Margin = new Thickness(0, 0, 9, 0) });
  titleRow.Children.Add(new TextBlock { Text = "Flight Bridge " + BuildInfo.Version, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(45, 52, 62)), VerticalAlignment = VerticalAlignment.Center });
  Grid.SetColumn(titleRow, 1); titleGrid.Children.Add(titleRow);
  var languageBox = new ComboBox { Width = 155, Height = 28, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, ItemsSource = AppLocalization.All, SelectedItem = language };
  languageBox.SelectionChanged += (s, e) => ChangeLanguage(languageBox.SelectedItem as AppLanguage); Grid.SetColumn(languageBox, 2); titleGrid.Children.Add(languageBox);
  var title = new Border { Background = Gradient(237, 239, 242, 183, 189, 198), BorderBrush = new SolidColorBrush(Color.FromRgb(132, 139, 149)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 8, 18, 8), Child = titleGrid }; Grid.SetRow(title, 0); shell.Children.Add(title);
  var scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetRow(scroll, 1); shell.Children.Add(scroll);
  var footer = new Border { Background = Gradient(211, 216, 222, 188, 194, 202), BorderBrush = new SolidColorBrush(Color.FromRgb(150, 157, 166)), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 8, 18, 8), Child = new TextBlock { Text = "© 2026 Denis Ugarov · " + F("VersionLabel", BuildInfo.Version), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(80, 88, 98)), HorizontalAlignment = HorizontalAlignment.Center } }; Grid.SetRow(footer, 2); shell.Children.Add(footer);
  window = new Window { Title = "Flight Bridge " + BuildInfo.Version, Width = 920, Height = 800, MinWidth = 680, MinHeight = 560, WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = new SolidColorBrush(Color.FromRgb(218, 222, 227)), FontFamily = new FontFamily("Segoe UI"), Foreground = new SolidColorBrush(Color.FromRgb(32, 44, 59)), Content = shell };
  window.Closing += (s, e) => { if (busy) { e.Cancel = true; MessageBox.Show(window, L("Busy"), "Flight Bridge", MessageBoxButton.OK, MessageBoxImage.Warning); } };
  window.Loaded += (s, e) => { Scan(); if (!render) CheckUpdates(false); };
  app.Run(window);
 }

 // ---------- profile choices (remembered between runs) ----------
 static Dictionary<string, string> LoadChoices() {
  var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
  try { if (File.Exists(ChoicesFile)) foreach (var c in XDocument.Load(ChoicesFile).Root.Elements("Choice")) { string t = (string)c.Attribute("Target"), s = (string)c.Attribute("Source"); if (!string.IsNullOrEmpty(t) && s != null) result[t] = s; } } catch { }
  return result;
 }
 static Dictionary<string, HashSet<string>> LoadSkips() {
  var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
  try { if (File.Exists(ChoicesFile)) foreach (var c in XDocument.Load(ChoicesFile).Root.Elements("Skip")) { string t = (string)c.Attribute("Target"), a = (string)c.Attribute("Action"); if (string.IsNullOrEmpty(t) || string.IsNullOrEmpty(a)) continue; if (!result.ContainsKey(t)) result[t] = new HashSet<string>(); result[t].Add(a); } } catch { }
  return result;
 }
 static void SaveAll(Dictionary<string, string> choices, Dictionary<string, HashSet<string>> skips) {
  Directory.CreateDirectory(DataFolder);
  new XDocument(new XElement("Choices",
   choices.Select(p => new XElement("Choice", new XAttribute("Target", p.Key), new XAttribute("Source", p.Value))),
   skips.SelectMany(p => p.Value.Select(a => new XElement("Skip", new XAttribute("Target", p.Key), new XAttribute("Action", a)))))).Save(ChoicesFile);
 }
 static void SaveChoice(string target, string source) { var all = LoadChoices(); if (source == null) all.Remove(target); else all[target] = source; SaveAll(all, LoadSkips()); }
 static void SkipActions(string target, IEnumerable<string> actions) { var skips = LoadSkips(); if (!skips.ContainsKey(target)) skips[target] = new HashSet<string>(); foreach (var a in actions) skips[target].Add(a); SaveAll(LoadChoices(), skips); }
 static void ResetSkips(string target) { var skips = LoadSkips(); skips.Remove(target); SaveAll(LoadChoices(), skips); }

 // ---------- scan and draw ----------
 static async void Scan() {
  window.IsEnabled = false; content.Children.Clear(); content.Children.Add(Text("Flight Bridge", 30)); content.Children.Add(Text(L("Scanning"), 18, Muted));
  try {
   var choices = LoadChoices(); var skips = LoadSkips();
   stores = await Task.Run(() => AutoMigration.Discover());
   plan = await Task.Run(() => AutoMigration.Build(stores, choices, skips));
   legacyRepair = SafeSessions().FirstOrDefault(m => SafeLegacyRepair(m));
   Draw();
  } catch (Exception ex) { DrawFailure(L("OperationFailed"), ErrorText(ex)); }
  finally { window.IsEnabled = true; if (render) RenderAndClose(); }
 }

 static void Rebuild() {
  try { plan = AutoMigration.Build(stores, LoadChoices(), LoadSkips()); Draw(); } catch (Exception ex) { DrawFailure(L("OperationFailed"), ErrorText(ex)); }
 }

 static void Draw() {
  bool repair = legacyRepair != null;
  content.Children.Clear();
  content.Children.Add(Text(plan.Ready && !repair ? L("Ready") : L("Action"), 26));
  string intro = plan.Ready ? L("ReadyDescription")
   : (language.Code == "ru" ? plan.Issues.FirstOrDefault() : null) ?? L("NoCompatible");
  content.Children.Add(Text(intro, 15, Muted));

  if (repair) {
   var box = new StackPanel();
   box.Children.Add(Text(L("LegacyTitle"), 18));
   box.Children.Add(Text(L("LegacyText"), 13, Muted));
   box.Children.Add(MakeButton(L("LegacyButton"), RepairLegacy, true));
   content.Children.Add(Card(box));
  }

  if (plan.Changes.Count > 0) {
   var summary = new StackPanel();
   summary.Children.Add(Text(L("Planned"), 18));
   summary.Children.Add(Text(F("Profiles", plan.Changes.Count) + "   ·   " + F("Assignments", plan.Changes.Sum(p => p.Copied)) + "   ·   " + F("Axes", plan.Changes.Sum(p => p.Axes)), 14, Muted));
   foreach (var change in plan.Changes) summary.Children.Add(Text("• " + ChangeLine(change), 13));
   content.Children.Add(Card(summary));
  }

  var conflicts = plan.Changes.SelectMany(c => c.Conflicts.Select(x => new { Change = c, Conflict = x })).ToList();
  var skips = LoadSkips();
  var skipped = plan.Choices.Where(c => skips.ContainsKey(c.Target.Path) && skips[c.Target.Path].Count > 0).ToList();
  if (conflicts.Count > 0 || skipped.Count > 0) {
   var box = new StackPanel();
   box.Children.Add(Text(L("ConflictsTitle"), 18));
   if (conflicts.Count > 0) box.Children.Add(Text(L("ConflictsHelp"), 13, Muted));
   foreach (var item in conflicts) {
    string target = item.Change.Target.Path; var transferred = item.Conflict.Transferred.ToList();
    box.Children.Add(Text(F("ConflictLine", item.Change.Target.Name, item.Conflict.Context, string.Join(", ", item.Conflict.Actions)), 13));
    box.Children.Add(MakeButton(F("ConflictSkip", string.Join(", ", transferred)), () => { SkipActions(target, transferred); Rebuild(); }));
   }
   foreach (var choice in skipped) {
    string target = choice.Target.Path;
    box.Children.Add(Text(F("SkippedByYou", choice.Target.Name, string.Join(", ", skips[target])), 13, Muted));
    box.Children.Add(MakeButton(L("ResetSkips"), () => { ResetSkips(target); Rebuild(); }));
   }
   content.Children.Add(Card(box));
  }

  if (plan.Choices.Count > 0) {
   var box = new StackPanel();
   box.Children.Add(Text(L("ChoicesTitle"), 18));
   box.Children.Add(Text(L("ChoicesHelp"), 13, Muted));
   foreach (var choice in plan.Choices) box.Children.Add(ChoiceRow(choice));
   content.Children.Add(Card(box));
  }

  if (plan.MissingDevices.Count > 0) {
   var box = new StackPanel();
   box.Children.Add(Text(L("MissingTitle"), 18));
   foreach (var device in plan.MissingDevices) box.Children.Add(Text("• " + device, 13));
   box.Children.Add(Text(L("MissingHelp"), 13, Muted));
   content.Children.Add(Card(box));
  }

  status = Text(plan.Ready || repair ? L("CloseApps") : L("NothingChanged"), 14);
  content.Children.Add(status);
  var actions = new WrapPanel();
  transfer = MakeButton(L("Transfer"), Transfer, true); transfer.IsEnabled = plan.Ready && !repair; actions.Children.Add(transfer);
  actions.Children.Add(MakeButton(L("Rescan"), Scan));
  actions.Children.Add(MakeButton(L("Backups"), ShowBackups));
  content.Children.Add(actions);

  var details = new StackPanel();
  foreach (var store in plan.Stores) details.Children.Add(Text(F("GameProfiles", store.Year == "2020" ? "MSFS 2020" : "MSFS 2024", store.Edition == "Steam" ? "Steam" : "Microsoft Store", store.Profiles.Count), 13));
  foreach (var change in plan.Changes) foreach (var warning in change.Warnings.Take(40)) details.Children.Add(Text("   ! " + change.Target.Name + ": " + warning, 12, Muted));
  foreach (var change in plan.Changes) foreach (var line in change.Skipped.Take(40)) details.Children.Add(Text("   − " + change.Target.Name + ": " + line, 12, Muted));
  if (language.Code == "ru") { foreach (var issue in plan.Issues.Skip(1)) details.Children.Add(Text(issue, 12, ErrorBrush)); foreach (var notice in plan.Notices) details.Children.Add(Text(notice, 12, Muted)); }
  content.Children.Add(new Expander { Header = L("Details"), Content = details, Margin = new Thickness(0, 14, 0, 4) });

  var backup = new StackPanel();
  backup.Children.Add(Text(L("BackupStored"), 13)); backup.Children.Add(Text(backupRoot, 12, Muted));
  backup.Children.Add(MakeButton(L("ChangeBackup"), ChooseBackupRoot));
  backup.Children.Add(MakeButton(L("SaveReport"), SaveDiagnostic));
  backup.Children.Add(MakeButton(L("CheckUpdates"), () => CheckUpdates(true)));
  var beta = new CheckBox { Content = L("BetaChannel"), IsChecked = BetaChannel, Margin = new Thickness(0, 6, 0, 6), FontSize = 13 };
  beta.Click += (s, e) => { Directory.CreateDirectory(DataFolder); File.WriteAllText(ChannelFile, beta.IsChecked == true ? "beta" : "stable"); };
  backup.Children.Add(beta);
  content.Children.Add(new Expander { Header = L("BackupSection"), Content = backup, Margin = new Thickness(0, 4, 0, 0) });

  if (SafeSessions().Any(m => SafeState(m) == "Pending" || SafeState(m) == "Restoring")) { transfer.IsEnabled = false; ShowStatus(L("Interrupted"), true); }
 }

 static string ChangeLine(Plan change) {
  string line = F("ChangeResult", change.Source.Name, change.Target.Name, change.Copied, change.Axes);
  if (change.Added > 0) line += ", " + F("AddedActions", change.Added);
  if (change.Replaced > 0) line += ", " + F("ReplacesOwn", change.Replaced);
  if (change.Skipped.Count > 0) line += ", " + F("Unchanged", change.Skipped.Count);
  return line;
 }

 static UIElement ChoiceRow(ProfileChoice choice) {
  var row = new StackPanel { Margin = new Thickness(0, 8, 0, 4) };
  row.Children.Add(Text(F("ChoiceFor", choice.Target.Name, AutoMigration.Device(choice.Target)), 14));
  if (choice.ChosenPath == null && choice.Replaced > 0) row.Children.Add(Text(F("OwnBindingsHint", choice.Replaced), 12, ErrorBrush));
  var items = new List<KeyValuePair<string, string>>();
  if (choice.ChosenPath == null) items.Add(new KeyValuePair<string, string>(null, L("ChoosePrompt")));
  foreach (var c in choice.Candidates) items.Add(new KeyValuePair<string, string>(c.Path, c.Name + "  ·  " + F("Assignments", c.Device.Descendants("Action").Count(a => a.Elements("Primary").Any() || a.Elements("Secondary").Any())) + "  ·  " + File.GetLastWriteTime(c.Path).ToString("yyyy-MM-dd")));
  items.Add(new KeyValuePair<string, string>("", L("DontTransfer")));
  var box = new ComboBox { Width = 600, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = items, DisplayMemberPath = "Value", FontSize = 13 };
  box.SelectedItem = items.First(i => i.Key == choice.ChosenPath);
  box.SelectionChanged += (s, e) => {
   var picked = (KeyValuePair<string, string>)box.SelectedItem;
   if (picked.Key == null) return;
   SaveChoice(choice.Target.Path, picked.Key);
   Rebuild();
  };
  row.Children.Add(box);
  return row;
 }

 static void DrawFailure(string heading, string message) {
  content.Children.Clear(); content.Children.Add(Text("Flight Bridge", 30)); content.Children.Add(Text(heading, 22));
  status = Text(message, 15, ErrorBrush); content.Children.Add(status);
  var actions = new WrapPanel(); actions.Children.Add(MakeButton(L("Rescan"), Scan, true)); actions.Children.Add(MakeButton(L("Backups"), ShowBackups)); content.Children.Add(actions);
 }

 static string[] SafeSessions() { try { return MigrationTransaction.Sessions(backupRoot); } catch { return new string[0]; } }
 static string SafeState(string manifest) { return MigrationTransaction.SafeState(manifest); }
 static bool SafeLegacyRepair(string manifest) { try { return MigrationTransaction.NeedsLegacyRepair(manifest); } catch { return false; } }
 static void ChangeLanguage(AppLanguage selected) { if (selected == null || selected.Code == language.Code) return; language = selected; Directory.CreateDirectory(DataFolder); File.WriteAllText(LanguagePreference, language.Code); if (plan != null) Draw(); DrawUpdateBar(); }
 static void ChooseBackupRoot() { using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = L("BackupDescription"), SelectedPath = backupRoot }) if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) { backupRoot = dialog.SelectedPath; Directory.CreateDirectory(DataFolder); File.WriteAllText(Preferences, backupRoot); Draw(); } }
 static void SaveDiagnostic() { string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Flight Bridge"); Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "diagnostics.txt"), AutoMigration.RedactedReport(plan)); ShowStatus(L("DiagnosticSaved")); }

 // ---------- transfer ----------
 static async void Transfer() {
  string list = string.Join("\n", plan.Changes.Select(c => "• " + ChangeLine(c)));
  if (MessageBox.Show(window, F("ConfirmText", list), L("ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
  var approved = PlanApproval.Of(plan);
  window.IsEnabled = false; busy = true;
  try {
   AutoMigration.RequireClosed(plan.Stores);
   var choices = LoadChoices(); var skips = LoadSkips();
   var fresh = await Task.Run(() => AutoMigration.Build(AutoMigration.Discover(), choices, skips));
   // Write only what the user confirmed: same files, same contents, same result (FB-003).
   string difference = fresh.Ready ? approved.Difference(fresh) : L("StateChanged");
   if (difference != null) { busy = false; plan = fresh; Draw(); ShowStatus(F("PlanChanged", difference), true); return; }
   string result = await Task.Run(() => MigrationTransaction.Execute(fresh, backupRoot, () => AutoMigration.RequireClosed(fresh.Stores), null));
   busy = false;
   transfer.IsEnabled = false; ShowStatus(L("TransferDone"));
   MessageBox.Show(window, F("TransferMessage", Path.GetDirectoryName(result)), L("TransferTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
  } catch (Exception ex) { ShowStatus(ErrorText(ex), true); }
  finally { busy = false; window.IsEnabled = true; }
 }

 /// <summary>Step 1 of repairing a 0.5.0 transfer: restore only, then rescan. The new transfer is confirmed separately (FB-004).</summary>
 static async void RepairLegacy() {
  if (legacyRepair == null) return;
  if (MessageBox.Show(window, L("LegacyConfirm"), L("LegacyTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
  window.IsEnabled = false; busy = true;
  try {
   var current = await Task.Run(() => AutoMigration.Discover());
   AutoMigration.RequireClosed(current);
   string repair = legacyRepair;
   await Task.Run(() => { MigrationTransaction.CheckInstallation(repair, current); MigrationTransaction.Restore(repair, () => AutoMigration.RequireClosed(current)); });
   busy = false; window.IsEnabled = true;
   MessageBox.Show(window, L("Restored"), L("RestoreTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
   Scan();
  } catch (Exception ex) { ShowStatus(ErrorText(ex), true); }
  finally { busy = false; window.IsEnabled = true; }
 }

 // ---------- backups ----------
 static string StateText(string state) {
  switch (state) { case "Completed": return L("StateCompleted"); case "Restored": return L("StateRestored"); case "Pending": return L("StatePending"); case "Restoring": return L("StateRestoring"); case "Preparing": return L("StatePreparing"); default: return L("StateInvalid"); }
 }
 static string SessionDate(string manifest) { try { return File.GetLastWriteTime(manifest).ToString("yyyy-MM-dd HH:mm"); } catch { return "?"; } }

 static void ShowBackups() {
  var dialog = new Window { Title = L("BackupsTitle"), Owner = window, Width = 720, Height = 480, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = new FontFamily("Segoe UI"), Background = new SolidColorBrush(Color.FromRgb(232, 235, 239)) };
  var root = new DockPanel { Margin = new Thickness(20) };
  var info = Text(backupRoot, 12, Muted); DockPanel.SetDock(info, Dock.Top); root.Children.Add(info);
  var buttons = new WrapPanel(); DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
  var message = Text("", 13); DockPanel.SetDock(message, Dock.Bottom); root.Children.Add(message);
  var listBox = new ListBox { FontSize = 13, Margin = new Thickness(0, 8, 0, 8) }; root.Children.Add(listBox);
  Action fill = () => {
   listBox.Items.Clear();
   foreach (string m in SafeSessions()) {
    string state = SafeState(m);
    listBox.Items.Add(new ListBoxItem { Tag = m, Content = F("BackupLine", SessionDate(m), StateText(state), MigrationTransaction.ChangeCount(m)), IsEnabled = state == "Completed" || state == "Pending" || state == "Restoring" });
   }
   if (listBox.Items.Count == 0) message.Text = L("BackupsEmpty");
   var first = listBox.Items.Cast<ListBoxItem>().FirstOrDefault(i => i.IsEnabled); if (first != null) listBox.SelectedItem = first;
  };
  var restore = MakeButton(L("RestoreSelected"), null, true);
  restore.Click += async (s, e) => {
   var item = listBox.SelectedItem as ListBoxItem; if (item == null) return;
   string manifest = (string)item.Tag;
   if (MessageBox.Show(dialog, F("RestoreConfirm", SessionDate(manifest)), L("RestoreTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
   dialog.IsEnabled = false; busy = true;
   try {
    var current = await Task.Run(() => AutoMigration.Discover());
    AutoMigration.RequireClosed(current);
    await Task.Run(() => MigrationTransaction.CheckInstallation(manifest, current));
    var undetected = await Task.Run(() => MigrationTransaction.UndetectedRoots(manifest, current));
    if (undetected.Count > 0 && MessageBox.Show(dialog, F("UndetectedConfirm", string.Join("\n", undetected)), L("RestoreTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
    await Task.Run(() => MigrationTransaction.Restore(manifest, () => AutoMigration.RequireClosed(current)));
    message.Foreground = new SolidColorBrush(Color.FromRgb(64, 91, 74)); message.Text = L("Restored");
    MessageBox.Show(dialog, L("Restored"), L("RestoreTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
   } catch (Exception ex) { message.Foreground = ErrorBrush; message.Text = ErrorText(ex); }
   finally { busy = false; dialog.IsEnabled = true; fill(); }
  };
  buttons.Children.Add(restore);
  buttons.Children.Add(MakeButton(L("OpenFolder"), () => { Directory.CreateDirectory(backupRoot); Process.Start(new ProcessStartInfo(backupRoot) { UseShellExecute = true }); }));
  buttons.Children.Add(MakeButton(L("Close"), dialog.Close));
  dialog.Closing += (s, e) => { if (busy) e.Cancel = true; };
  dialog.Content = root; fill(); dialog.ShowDialog();
  Scan();
 }

 // ---------- updates through GitHub Releases ----------
 static async void CheckUpdates(bool userAsked) {
  try {
   bool beta = BetaChannel;
   update = await Task.Run(() => Updater.CheckForUpdate(beta));
   DrawUpdateBar();
   if (update == null && userAsked) MessageBox.Show(window, F("UpdateNone", BuildInfo.Version), "Flight Bridge", MessageBoxButton.OK, MessageBoxImage.Information);
  } catch (Exception ex) {
   if (userAsked) MessageBox.Show(window, F("UpdateFailed", ErrorText(ex)), "Flight Bridge", MessageBoxButton.OK, MessageBoxImage.Warning);
  }
 }

 static void DrawUpdateBar() {
  if (updateBar == null) return; updateBar.Children.Clear(); if (update == null) return;
  var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
  row.Children.Add(new TextBlock { Text = F("UpdateAvailable", update.Version, BuildInfo.Version), FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) });
  row.Children.Add(MakeButton(L("UpdateInstall"), InstallUpdate));
  updateBar.Children.Add(new Border { Background = Gradient(56, 125, 226, 31, 83, 174), Padding = new Thickness(44, 6, 44, 6), Child = row });
 }

 static async void InstallUpdate() {
  if (update == null) return;
  string notes = update.Notes ?? ""; if (notes.Length > 900) notes = notes.Substring(0, 900) + "…";
  if (MessageBox.Show(window, F("UpdateConfirm", update.Version, notes), "Flight Bridge", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
  window.IsEnabled = false;
  try {
   var release = update;
   string setup = await Task.Run(() => Updater.Download(release, percent => window.Dispatcher.BeginInvoke(new Action(() => ShowStatus(F("UpdateDownloading", percent))))));
   Updater.StartInstaller(setup);
   Application.Current.Shutdown();
  } catch (Exception ex) { window.IsEnabled = true; ShowStatus(F("UpdateFailed", ErrorText(ex)), true); }
 }

 static void RenderAndClose() { window.UpdateLayout(); var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using (var file = File.Create("preview-auto.png")) png.Save(file); Application.Current.Shutdown(); }
}
}
