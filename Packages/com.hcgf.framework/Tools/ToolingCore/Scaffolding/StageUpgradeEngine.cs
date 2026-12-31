using System;
using System.Collections.Generic;
using System.Linq;
using HCGF.Tooling.Core.Modules;

namespace HCGF.Tooling.Core.Scaffolding
{
    public sealed class StageUpgradePlan
    {
        public string CurrentStage { get; set; } = string.Empty;
        public GamePresetKind TargetStage { get; set; }
        public ModuleMutationPlan ModulePlan { get; set; }
        public List<string> ModulesToEnable { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Blockers { get; } = new List<string>();
        public string PreviewToken => ModulePlan != null ? ModulePlan.PreviewToken : (AlreadySatisfied ? "noop" : string.Empty);
        public bool AlreadySatisfied { get; set; }
        public bool CanApply => Blockers.Count == 0 && (AlreadySatisfied || (ModulePlan != null && ModulePlan.CanApply));
    }

    public sealed class StageUpgradeResult
    {
        public bool Succeeded { get; set; }
        public string Summary { get; set; } = string.Empty;
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Shared Prototype -> IAA -> Hybrid transactional stage upgrade engine used by both
    /// Unity Studio (1-click stage bar) and HCGF.Cli (hcgf stage plan/apply).
    /// </summary>
    public static class StageUpgradeEngine
    {
        public static StageUpgradePlan PlanUpgrade(
            string projectRoot,
            GamePresetKind targetStage,
            IEnumerable<string> extraSearchRoots = null)
        {
            var plan = new StageUpgradePlan { TargetStage = targetStage };
            if (targetStage == GamePresetKind.Custom)
            {
                plan.Blockers.Add("Target stage must be Minimal, Prototype, Casual, Iaa, or Hybrid.");
                return plan;
            }

            var profile = ProjectLockManager.ReadProfile(projectRoot);
            plan.CurrentStage = profile?.Preset ?? "Unknown";

            var targetModules = GameScaffoldingEngine.ResolvePresetModules(targetStage);
            var catalog = ModuleCatalogDiscovery.Discover(projectRoot, extraSearchRoots);
            var registered = new HashSet<string>(
                catalog.Modules.Where(m => m.State == "Registered").Select(m => m.Id),
                StringComparer.Ordinal);

            var missing = targetModules.Where(id => !registered.Contains(id)).ToList();
            plan.ModulesToEnable.AddRange(missing);

            if (missing.Count == 0)
            {
                plan.AlreadySatisfied = true;
                return plan;
            }

            var modPlan = ModulePlanEngine.PlanInstall(projectRoot, missing, extraSearchRoots);
            plan.ModulePlan = modPlan;
            plan.Warnings.AddRange(modPlan.Warnings);
            plan.Blockers.AddRange(modPlan.Blockers);

            if (targetStage == GamePresetKind.Iaa || targetStage == GamePresetKind.Hybrid)
            {
                plan.Warnings.Add("Commercial stages use DevSim providers in Editor/Development builds. Bind production SDK adapters before Release (enforced by HCGF003).");
            }

            return plan;
        }

        public static StageUpgradeResult ApplyUpgrade(
            string projectRoot,
            StageUpgradePlan plan,
            string previewToken)
        {
            var res = new StageUpgradeResult();
            if (plan == null || !plan.CanApply)
            {
                res.Errors.Add("Stage upgrade plan is not applicable.");
                if (plan != null) res.Errors.AddRange(plan.Blockers);
                return res;
            }

            if (!plan.AlreadySatisfied && plan.ModulePlan != null)
            {
                var exec = TransactionalPlanExecutor.Apply(projectRoot, plan.ModulePlan, previewToken);
                if (!exec.Succeeded)
                {
                    res.Errors.Add(exec.Error ?? "Transactional module plan failed.");
                    return res;
                }
            }

            var profile = ProjectLockManager.ReadProfile(projectRoot) ?? new GameProfileManifest();
            profile.Preset = plan.TargetStage.ToString();
            foreach (var mod in GameScaffoldingEngine.ResolvePresetModules(plan.TargetStage))
                if (!profile.SelectedModules.Contains(mod))
                    profile.SelectedModules.Add(mod);

            ProjectLockManager.GenerateAndWriteAll(
                projectRoot,
                profile: profile,
                migrationHistoryEntry: $"stage:{plan.CurrentStage}->{plan.TargetStage}");

            res.Succeeded = true;
            res.Summary = $"Upgraded project stage from {plan.CurrentStage} to {plan.TargetStage} (enabled {plan.ModulesToEnable.Count} module(s)).";
            return res;
        }
    }
}
