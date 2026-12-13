using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace FSMigrator {
/// <summary>
/// What the user confirmed: for every changed MSFS 2024 profile, the exact source and target file
/// contents (SHA-256) and the exact profile that will be written. Before writing, the freshly
/// rebuilt plan must match this snapshot, otherwise nothing is written (FB-003).
/// </summary>
public sealed class PlanApproval {
 sealed class Item { public string SourcePath, TargetPath, SourceHash, TargetHash, Output; }
 readonly List<Item> items;

 PlanApproval(List<Item> items) { this.items = items; }

 static string Sha(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""); }

 public static PlanApproval Of(AutomaticPlan plan) {
  return new PlanApproval(plan.Changes.Select(p => new Item {
   SourcePath = p.Source.Path, TargetPath = p.Target.Path,
   SourceHash = Sha(p.Source.OriginalBytes), TargetHash = Sha(p.Target.OriginalBytes),
   Output = Profile.FormatFragment(p.Output)
  }).ToList());
 }

 /// <summary>Null when the fresh plan writes exactly what was confirmed; otherwise a short reason.</summary>
 public string Difference(AutomaticPlan fresh) {
  if (fresh.Changes.Count != items.Count) return "Количество изменяемых профилей стало другим.";
  foreach (var p in fresh.Changes) {
   var item = items.FirstOrDefault(i => string.Equals(i.TargetPath, p.Target.Path, StringComparison.OrdinalIgnoreCase));
   if (item == null) return "Профиль «" + p.Target.Name + "» не был в подтверждённом плане.";
   if (!string.Equals(item.SourcePath, p.Source.Path, StringComparison.OrdinalIgnoreCase)) return "Для профиля «" + p.Target.Name + "» выбран другой источник.";
   if (item.SourceHash != Sha(p.Source.OriginalBytes)) return "Профиль MSFS 2020 «" + p.Source.Name + "» изменился после проверки.";
   if (item.TargetHash != Sha(p.Target.OriginalBytes)) return "Профиль MSFS 2024 «" + p.Target.Name + "» изменился после проверки (например, его синхронизировал Steam).";
   if (item.Output != Profile.FormatFragment(p.Output)) return "Результат для профиля «" + p.Target.Name + "» отличается от подтверждённого.";
  }
  return null;
 }
}
}
