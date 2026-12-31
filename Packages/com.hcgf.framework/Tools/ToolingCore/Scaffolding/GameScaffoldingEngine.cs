using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HCGF.Tooling.Core.ConfigPipeline;

namespace HCGF.Tooling.Core.Scaffolding
{
    public enum GamePresetKind : byte
    {
        Minimal = 0,
        Casual = 1,
        Iaa = 2,
        Hybrid = 3,
        Custom = 4,
        Prototype = 5
    }

    public sealed class CreateGameRequest
    {
        public string GameId { get; set; } = "com.studio.game";
        public string DisplayName { get; set; } = "New HCGF Game";
        public GamePresetKind Preset { get; set; } = GamePresetKind.Prototype;
        public ConfigSourceKind ConfigSource { get; set; } = ConfigSourceKind.Json;
        public List<string> CustomModules { get; set; } = new List<string>();
        public List<string> FeatureTemplates { get; set; } = new List<string>();
        public List<string> TargetPlatforms { get; set; } = new List<string> { "Android", "iOS", "WeChatMiniGame", "DouyinMiniGame" };
    }

    public sealed class CreateGamePreview
    {
        public List<string> SelectedModules { get; } = new List<string>();
        public List<string> PlannedFiles { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
        public bool CanApply => Errors.Count == 0;
    }

    public sealed class ScaffoldResult
    {
        public bool Succeeded { get; set; }
        public List<string> CreatedFiles { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Shared Create Game (5-step wizard) and Create Feature (vertical slice + passive MVP UI) engine.
    /// Zero UnityEngine references so Unity Studio UI and HCGF.Cli execute identical logic.
    /// </summary>
    public static class GameScaffoldingEngine
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly Regex PascalRegex = new Regex(@"^[A-Z][A-Za-z0-9]{1,40}$", RegexOptions.Compiled);

        public static List<string> ResolvePresetModules(GamePresetKind preset, IEnumerable<string> customModules = null)
        {
            var mods = new List<string> { "hcgf.runtime.core" };
            switch (preset)
            {
                case GamePresetKind.Minimal:
                    break;
                case GamePresetKind.Prototype:
                case GamePresetKind.Casual:
                    mods.AddRange(new[] { "hcgf.config", "hcgf.ui", "hcgf.audio", "hcgf.haptics", "hcgf.economy" });
                    break;
                case GamePresetKind.Iaa:
                    mods.AddRange(new[] { "hcgf.config", "hcgf.ui", "hcgf.audio", "hcgf.haptics", "hcgf.economy", "hcgf.monetization.core", "hcgf.monetization.ads" });
                    break;
                case GamePresetKind.Hybrid:
                    mods.AddRange(new[] { "hcgf.config", "hcgf.ui", "hcgf.audio", "hcgf.haptics", "hcgf.economy", "hcgf.online.cloud", "hcgf.monetization.core", "hcgf.monetization.ads", "hcgf.monetization.iap", "hcgf.monetization.opportunities" });
                    break;
                case GamePresetKind.Custom:
                    if (customModules != null)
                        foreach (var m in customModules)
                            if (!string.IsNullOrWhiteSpace(m) && !mods.Contains(m))
                                mods.Add(m.Trim());
                    break;
            }
            return mods;
        }

        public static CreateGamePreview PreviewCreateGame(string projectRoot, CreateGameRequest req)
            => PreviewCreateGame(projectRoot, req, null);

        public static CreateGamePreview PreviewCreateGame(string projectRoot, CreateGameRequest req, string templateRoot)
        {
            var preview = new CreateGamePreview();
            if (string.IsNullOrWhiteSpace(projectRoot))
            {
                preview.Errors.Add("A target project directory is required.");
                return preview;
            }
            if (req == null || string.IsNullOrWhiteSpace(req.GameId))
            {
                preview.Errors.Add("GameId is required (e.g. com.studio.orbitmerge).");
                return preview;
            }
            if (string.IsNullOrWhiteSpace(req.DisplayName))
            {
                preview.Errors.Add("DisplayName is required.");
                return preview;
            }

            // Validate optional packages too. Lock generation must not be the first
            // place we discover a broken file: reference after writing starter files.
            try { ProjectLockManager.ValidateLocalPackages(projectRoot, preview.Errors); }
            catch (Exception e) when (e is FormatException || e is ArgumentException ||
                e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
            {
                preview.Errors.Add("Cannot validate Packages/manifest.json or local package: " + e.Message);
            }
            if (preview.Errors.Count > 0) return preview;

            preview.SelectedModules.AddRange(ResolvePresetModules(req.Preset, req.CustomModules));
            preview.PlannedFiles.Add("ProjectSettings/HCGF/game-profile.json");
            preview.PlannedFiles.Add("ProjectSettings/HCGF/game-platforms.json");
            preview.PlannedFiles.Add("ProjectSettings/HCGF/hcgf-lock.json");

            if (req.ConfigSource == ConfigSourceKind.Json)
                preview.PlannedFiles.Add("Sources/ConfigSource/JSON/schema.json");
            else if (req.ConfigSource == ConfigSourceKind.Luban)
                preview.PlannedFiles.Add("Sources/ConfigSource/Luban/luban.conf");

            preview.PlannedFiles.Add("Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
            foreach (var planned in preview.PlannedFiles)
            {
                var target = Path.Combine(projectRoot, planned);
                if (File.Exists(target) || Directory.Exists(target))
                    preview.Errors.Add($"Cannot initialize over existing {planned}. Use upgrade for existing projects.");
            }

            var config = Path.Combine(projectRoot, "Sources", "ConfigSource");
            if (Directory.Exists(config) && Directory.EnumerateFiles(config, "*", SearchOption.AllDirectories)
                .Any(path => !path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path) != ".DS_Store"))
                preview.Errors.Add("Sources/ConfigSource already contains project data. Initialize in a fresh target.");

            var templates = templateRoot ?? Path.Combine(projectRoot, "Tools", "Templates", "ConfigSource");
            if (req.ConfigSource != ConfigSourceKind.None)
            {
                var entry = req.ConfigSource == ConfigSourceKind.Json ? "JSON/schema.json" : "Luban/luban.conf";
                if (!File.Exists(Path.Combine(templates, entry)))
                    preview.Errors.Add($"Missing config template {entry} under {templates}.");
            }
            if (req.FeatureTemplates != null)
            {
                var root = ResolveFeatureTemplateRoot(projectRoot, templates);
                foreach (var name in PlanFeatureTemplates(projectRoot, req.FeatureTemplates, root, preview.Errors))
                    preview.PlannedFiles.Add($"Assets/Game/Features/{name}/{name}Feature.cs");
            }

            if (req.Preset == GamePresetKind.Iaa || req.Preset == GamePresetKind.Hybrid)
                preview.Warnings.Add("Commercial presets require real production SDK adapters before Release builds (HCGF003 blocks DevelopmentSimulation providers in Release).");

            if (!string.IsNullOrWhiteSpace(projectRoot) && Directory.Exists(Path.Combine(projectRoot, "Packages")))
            {
                var plan = Modules.ModulePlanEngine.PlanInstall(projectRoot, preview.SelectedModules);
                foreach (var dep in plan.AutoPulledDependencies)
                    if (!preview.SelectedModules.Contains(dep)) preview.SelectedModules.Add(dep);
                foreach (var w in plan.Warnings)
                    if (!preview.Warnings.Contains(w)) preview.Warnings.Add(w);
                foreach (var b in plan.Blockers)
                    preview.Errors.Add(b);
            }

            return preview;
        }

        public static ScaffoldResult ApplyCreateGame(string projectRoot, CreateGameRequest req, string templateRoot = null)
        {
            var res = new ScaffoldResult();
            var preview = PreviewCreateGame(projectRoot, req, templateRoot);
            if (!preview.CanApply)
            {
                res.Errors.AddRange(preview.Errors);
                return res;
            }

            foreach (var dir in new[]
            {
                "Assets/Game/Core/Rules",
                "Assets/Game/Core/Configs/Generated",
                "Assets/Game/Features",
                "Assets/Game/Bootstrap/Generated",
                "Assets/Game/Configs/Tables",
                "Assets/Game/Configs/Localization",
                "Assets/Game/Scenes",
                "ProjectSettings/HCGF"
            })
            {
                Directory.CreateDirectory(Path.Combine(projectRoot, dir.Replace('/', Path.DirectorySeparatorChar)));
            }

            // Copy strictly ONE config source template (enforcing Single-ConfigSource)
            var tplRoot = templateRoot ?? Path.Combine(projectRoot, "Tools", "Templates", "ConfigSource");
            if (req.ConfigSource != ConfigSourceKind.None)
            {
                var folder = req.ConfigSource == ConfigSourceKind.Json ? "JSON" : "Luban";
                var dst = Path.Combine(projectRoot, "Sources", "ConfigSource", folder);
                CopyDirectory(Path.Combine(tplRoot, folder), dst, projectRoot, res.CreatedFiles);
            }

            var profile = new GameProfileManifest
            {
                GameId = req.GameId,
                DisplayName = req.DisplayName,
                Preset = req.Preset.ToString(),
                ConfigSource = req.ConfigSource.ToString().ToLowerInvariant(),
                SelectedModules = preview.SelectedModules
            };
            var platforms = new GamePlatformsManifest
            {
                TargetPlatforms = req.TargetPlatforms ?? new List<string> { "Android", "iOS" }
            };

            // Ensure blank-project starter .asmdef files and GameLifetimeScope.cs exist so a brand-new project compiles out of the box
            EnsureStarterAssemblyFiles(projectRoot, res.CreatedFiles);

            // Wire Game.Bootstrap.asmdef references and compute shared-assembly deactivations dynamically from catalog (ZERO preset hardcoding!)
            var bootstrapAsm = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Game.Bootstrap.asmdef");
            var autoDeactivate = new SortedSet<string>(StringComparer.Ordinal);
            if (File.Exists(bootstrapAsm))
            {
                var catalog = Modules.ModuleCatalogDiscovery.Discover(projectRoot);
                var selectedSet = new HashSet<string>(preview.SelectedModules, StringComparer.Ordinal);
                var asmRefs = new List<string>();
                foreach (var modId in preview.SelectedModules)
                {
                    var entry = catalog.Modules.FirstOrDefault(m => string.Equals(m.Id, modId, StringComparison.Ordinal));
                    if (entry != null && !string.IsNullOrEmpty(entry.AssemblyName) && !asmRefs.Contains(entry.AssemblyName))
                        asmRefs.Add(entry.AssemblyName);
                }
                // Include transitive provider assemblies discovered by ModulePlanEngine (not only Hybrid)
                var installPlan = Modules.ModulePlanEngine.PlanInstall(projectRoot, preview.SelectedModules);
                foreach (var addRef in installPlan.AddedAssemblyRefs)
                    if (!string.IsNullOrEmpty(addRef) && !asmRefs.Contains(addRef))
                        asmRefs.Add(addRef);
                if ((req.Preset == GamePresetKind.Hybrid || selectedSet.Contains("hcgf.online.cloud") || selectedSet.Contains("hcgf.monetization.iap"))
                    && !asmRefs.Contains("HCGF.Network"))
                    asmRefs.Add("HCGF.Network");
                if (asmRefs.Count > 0)
                {
                    Modules.TransactionalPlanExecutor.UpdateBootstrapAsmdef(projectRoot, asmRefs, new List<string>());
                    res.CreatedFiles.Add("Assets/Game/Bootstrap/Game.Bootstrap.asmdef");

                    var asmRefSet = new HashSet<string>(asmRefs, StringComparer.Ordinal);
                    foreach (var mod in catalog.Modules)
                    {
                        if (!selectedSet.Contains(mod.Id) &&
                            !string.IsNullOrEmpty(mod.AssemblyName) &&
                            asmRefSet.Contains(mod.AssemblyName))
                        {
                            autoDeactivate.Add(mod.Id);
                        }
                    }
                }
            }

            var compPath = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Generated", "CompositionSelection.g.cs");
            var compSb = new StringBuilder();
            compSb.AppendLine("// <auto-generated by HCGF.Tooling.Core - DO NOT EDIT MANUALLY />");
            compSb.AppendLine("using HCGF.Contracts.Modules;");
            compSb.AppendLine();
            compSb.AppendLine("[assembly: HcgfBootstrapAssembly]");
            foreach (var deactId in autoDeactivate)
                compSb.AppendLine($"[assembly: HcgfDeactivateModule(\"{deactId}\")]");
            File.WriteAllText(compPath, compSb.ToString(), Utf8NoBom);
            res.CreatedFiles.Add("Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");

            // Copy selected copyable Feature Templates into Assets/Game/Features/<Name>/
            if (req.FeatureTemplates != null && req.FeatureTemplates.Count > 0)
            {
                var featureTplRoot = ResolveFeatureTemplateRoot(projectRoot, templateRoot);
                var importRes = ImportFeatureTemplates(projectRoot, req.FeatureTemplates, featureTplRoot);
                res.CreatedFiles.AddRange(importRes.CreatedFiles);
                if (!importRes.Succeeded)
                {
                    res.Errors.AddRange(importRes.Errors);
                    return res;
                }
            }

            ProjectLockManager.GenerateAndWriteAll(projectRoot, profile, platforms);
            res.CreatedFiles.Add("ProjectSettings/HCGF/game-profile.json");
            res.CreatedFiles.Add("ProjectSettings/HCGF/game-platforms.json");
            res.CreatedFiles.Add("ProjectSettings/HCGF/hcgf-lock.json");

            res.Succeeded = true;
            return res;
        }

        public static IReadOnlyList<string> ListAvailableFeatureTemplates(string featureTemplateRoot)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(featureTemplateRoot) || !Directory.Exists(featureTemplateRoot))
                return list;
            foreach (var dir in Directory.GetDirectories(featureTemplateRoot))
                list.Add(Path.GetFileName(dir));
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        public static ScaffoldResult ImportFeatureTemplates(string projectRoot, IEnumerable<string> templateNames, string featureTemplateRoot = null)
        {
            var res = new ScaffoldResult();
            if (string.IsNullOrWhiteSpace(projectRoot) || templateNames == null)
            {
                res.Succeeded = true;
                return res;
            }

            var root = featureTemplateRoot ?? Path.Combine(projectRoot, "Tools", "Templates", "Features");
            var names = PlanFeatureTemplates(projectRoot, templateNames, root, res.Errors);
            if (res.Errors.Count > 0) return res;
            foreach (var name in names)
            {
                var dst = Path.Combine(projectRoot, "Assets", "Game", "Features", name);
                CopyDirectory(Path.Combine(root, name), dst, projectRoot, res.CreatedFiles);
            }

            res.Succeeded = true;
            return res;
        }

        private static List<string> PlanFeatureTemplates(string projectRoot, IEnumerable<string> templateNames,
            string root, List<string> errors)
        {
            var names = new List<string>();
            foreach (var rawName in templateNames)
            {
                if (string.IsNullOrWhiteSpace(rawName)) continue;
                var name = rawName.Trim();
                if (!PascalRegex.IsMatch(name))
                {
                    errors.Add($"Feature template name '{name}' must be PascalCase alphanumeric.");
                    continue;
                }

                var src = Path.Combine(root, name);
                var dst = Path.Combine(projectRoot, "Assets", "Game", "Features", name);
                if (!Directory.Exists(src) || !Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).Any())
                    errors.Add($"Feature template '{name}' missing or empty under '{root}'.");
                else if (File.Exists(dst) || Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).Any(file =>
                {
                    var target = Path.Combine(dst, FileOwnershipClassifier.GetRelativePathCompat(src, file));
                    return File.Exists(target) || Directory.Exists(target);
                }))
                    errors.Add($"Feature template '{name}' would overwrite existing files.");
                else if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    names.Add(name);
            }
            return names;
        }

        private static string ResolveFeatureTemplateRoot(string projectRoot, string configTemplateRoot)
        {
            if (!string.IsNullOrWhiteSpace(configTemplateRoot))
            {
                var trimmed = configTemplateRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrWhiteSpace(parent))
                {
                    var sibling = Path.Combine(parent, "Features");
                    if (Directory.Exists(sibling)) return sibling;
                }
            }
            return Path.Combine(projectRoot, "Tools", "Templates", "Features");
        }

        public static ScaffoldResult CreateFeature(
            string projectRoot,
            string featureName,
            bool withUiWindow = true,
            string uiLayer = "Popup",
            bool withSaveModel = false)
        {
            var res = new ScaffoldResult();
            if (string.IsNullOrWhiteSpace(featureName) || !PascalRegex.IsMatch(featureName))
            {
                res.Errors.Add($"Feature name '{featureName}' must be PascalCase alphanumeric (e.g. DailyBonus).");
                return res;
            }

            var featureDir = Path.Combine(projectRoot, "Assets", "Game", "Features", featureName);
            Directory.CreateDirectory(featureDir);

            // Optional declarative [HcgfSave] model (Roslyn generates zero-alloc SaveBinaryIO codec + DI registration)
            if (withSaveModel)
            {
                var savePath = Path.Combine(featureDir, featureName + "Save.cs");
                if (!File.Exists(savePath))
                {
                    File.WriteAllText(savePath, BuildSaveModelTemplate(featureName), Utf8NoBom);
                    res.CreatedFiles.Add($"Assets/Game/Features/{featureName}/{featureName}Save.cs");
                }
            }

            // 1. Auto-wired L1 UseCase ([HcgfFeature]: zero manual Bootstrap edits)
            var useCasePath = Path.Combine(featureDir, featureName + "UseCase.cs");
            if (!File.Exists(useCasePath))
            {
                File.WriteAllText(useCasePath, BuildUseCaseTemplate(featureName, withSaveModel), Utf8NoBom);
                res.CreatedFiles.Add($"Assets/Game/Features/{featureName}/{featureName}UseCase.cs");
            }

            // 2. v2 Minimal 2-file UI (View + unified WindowPresenter, auto-registered via [HcgfWindow])
            if (withUiWindow)
            {
                var viewPath = Path.Combine(featureDir, featureName + "View.cs");
                var presenterPath = Path.Combine(featureDir, featureName + "Presenter.cs");
                if (!File.Exists(viewPath))
                {
                    File.WriteAllText(viewPath, BuildViewTemplate(featureName), Utf8NoBom);
                    res.CreatedFiles.Add($"Assets/Game/Features/{featureName}/{featureName}View.cs");
                }
                if (!File.Exists(presenterPath))
                {
                    File.WriteAllText(presenterPath, BuildPresenterTemplate(featureName, uiLayer), Utf8NoBom);
                    res.CreatedFiles.Add($"Assets/Game/Features/{featureName}/{featureName}Presenter.cs");
                }
            }

            var testDir = Path.Combine(projectRoot, "Assets", "Game", "Tests", "PlayMode");
            Directory.CreateDirectory(testDir);
            var testPath = Path.Combine(testDir, featureName + "PlayTests.cs");
            if (!File.Exists(testPath))
            {
                File.WriteAllText(testPath, BuildFeatureTestTemplate(featureName, withSaveModel), Utf8NoBom);
                res.CreatedFiles.Add($"Assets/Game/Tests/PlayMode/{featureName}PlayTests.cs");
            }

            // Auto-sync lock manifest when project is already initialized (zero manual CLI lock step)
            var lockPath = Path.Combine(projectRoot, "ProjectSettings", "HCGF", "hcgf-lock.json");
            if (File.Exists(lockPath))
            {
                try { ProjectLockManager.GenerateAndWriteAll(projectRoot); }
                catch { /* Keep scaffolding resilient when running on minimal temp directories */ }
            }

            res.Succeeded = true;
            return res;
        }

        private static string BuildSaveModelTemplate(string name)
        {
            var key = "game." + name.ToLowerInvariant();
            return $@"using HCGF.Contracts.Save;

namespace Game.Features.{name}
{{
    /// <summary>
    /// Declarative v2 save model for {name}. HCGF.Codegen generates zero-GC binary serialization
    /// and automatic DI registration at compile time.
    /// </summary>
    [HcgfSave(""{key}"", Version = 1)]
    public sealed partial class {name}Save
    {{
        [SaveField(0)] public int Count {{ get; set; }}
    }}
}}
";
        }

        private static string BuildUseCaseTemplate(string name, bool withSaveModel)
        {
            var lower = name.ToLowerInvariant();
            if (withSaveModel)
            {
                return $@"using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;

namespace Game.Features.{name}
{{
    /// <summary>
    /// Auto-wired v2 feature UseCase for {name}. Fill in feature rules here; no Bootstrap edits required.
    /// </summary>
    [HcgfFeature]
    public sealed class {name}UseCase
    {{
        private readonly IGameSave _save;

        public {name}UseCase(IGameSave save) => _save = save;

        public int Count => _save.Read<{name}Save>().Count;

        public OperationResult Execute(string idempotencyKey = null)
        {{
            return _save.Commit(tx =>
            {{
                tx.Edit<{name}Save>().Count++;
            }}, idempotencyKey: idempotencyKey ?? ""{lower}:step"" + (Count + 1));
        }}
    }}
}}
";
            }

            return $@"using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;

namespace Game.Features.{name}
{{
    /// <summary>
    /// Auto-wired v2 feature UseCase for {name}. Fill in feature rules here; no Bootstrap edits required.
    /// </summary>
    [HcgfFeature]
    public sealed class {name}UseCase
    {{
        private readonly IGameSave _save;

        public {name}UseCase(IGameSave save) => _save = save;

        public OperationResult Execute(string idempotencyKey = null)
        {{
            return _save.Commit(_ => {{ }}, idempotencyKey: idempotencyKey);
        }}
    }}
}}
";
        }

        private static string BuildViewTemplate(string name)
        {
            return $@"#if UNITY_5_3_OR_NEWER
using HCGF.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Features.{name}
{{
    /// <summary>
    /// Minimal v2 passive uGUI View for {name}. Inherit ViewBase and expose UI controls/render methods only.
    /// </summary>
    public sealed class {name}View : ViewBase
    {{
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _actionButton;
        [SerializeField] private Button _closeButton;

        public Button ActionButton => _actionButton;
        public Button CloseButton => _closeButton;

        public void Render(string title, string status)
        {{
            if (_titleText != null) _titleText.text = title ?? string.Empty;
            if (_statusText != null) _statusText.text = status ?? string.Empty;
        }}
    }}
}}
#else
using HCGF.Contracts.UI;

namespace Game.Features.{name}
{{
    public sealed class {name}View : IWindowView
    {{
        public string LastTitle {{ get; private set; }}
        public string LastStatus {{ get; private set; }}
        public void Render(string title, string status) {{ LastTitle = title; LastStatus = status; }}
        public void SetVisible(bool visible) {{ }}
        public void DestroyView() {{ }}
    }}
}}
#endif
";
        }

        private static string BuildFeatureTestTemplate(string name, bool withSaveModel)
        {
            var modelWire = withSaveModel
                ? $"var model = new {name}Save();\n            var models = new ISaveableModel[] {{ model, claims }};"
                : "var models = new ISaveableModel[] { claims };";
            return $@"#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using Game.Features.{name};

namespace Game.Tests.PlayMode
{{
    public sealed class {name}PlayTests
    {{
        [Test]
        public void {name}UseCase_Executes_Atomically()
        {{
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope(""com.studio.test"", ""app"", PlayerId.Parse(""p1"")), isAuthenticated: false);
            var claims = new LocalClaimLedgerModel();
            {modelWire}
            var rawSave = new ShardedSaveService(new InMemoryBucketStore(), session, models);
            rawSave.LoadForCurrentSession();

            var useCase = new {name}UseCase(new GameSaveService(rawSave, models, claims));
            var result = useCase.Execute(""{name.ToLowerInvariant()}:1"");
            Assert.IsTrue(result.Succeeded);
        }}
    }}
}}
#endif
";
        }

        private static string BuildPresenterTemplate(string name, string uiLayer)
        {
            var addr = "ui/" + name.ToLowerInvariant();
            return $@"using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;

namespace Game.Features.{name}
{{
    /// <summary>
    /// Auto-wired v2 WindowPresenter for {name}. Open anywhere with: await _ui.OpenAsync&lt;{name}Presenter&gt;(ct);
    /// </summary>
    [HcgfWindow(Layer = UILayer.{uiLayer}, Cache = false, CloseOnBack = true, Address = ""{addr}"")]
    public sealed class {name}Presenter : WindowPresenter<{name}View>
    {{
        private readonly {name}UseCase _useCase;
        private readonly IUI _ui;

        public {name}Presenter({name}UseCase useCase, IUI ui)
        {{
            _useCase = useCase;
            _ui = ui;
        }}

        protected override UniTask OnOpenAsync(CancellationToken ct)
        {{
#if UNITY_5_3_OR_NEWER
            BindClick(View.ActionButton, OnAction);
            BindClick(View.CloseButton, () => _ui.Close<{name}Presenter>());
#endif
            View?.Render(""{name}"", ""Ready"");
            return UniTask.CompletedTask;
        }}

        private void OnAction()
        {{
            var result = _useCase.Execute();
            View?.Render(""{name}"", result.Succeeded ? ""Done!"" : result.Reason.ToString());
        }}
    }}
}}
";
        }

        private static void EnsureStarterAssemblyFiles(string projectRoot, List<string> createdFiles)
        {
            var coreAsm = Path.Combine(projectRoot, "Assets", "Game", "Core", "Game.Core.asmdef");
            if (!File.Exists(coreAsm))
            {
                File.WriteAllText(coreAsm,
                    "{\n  \"name\": \"Game.Core\",\n  \"rootNamespace\": \"Game.Core\",\n  \"references\": [\n    \"HCGF.Kernel\"\n  ],\n  \"noEngineReferences\": true\n}\n",
                    Utf8NoBom);
                createdFiles.Add("Assets/Game/Core/Game.Core.asmdef");
            }

            var featAsm = Path.Combine(projectRoot, "Assets", "Game", "Features", "Game.Features.asmdef");
            if (!File.Exists(featAsm))
            {
                File.WriteAllText(featAsm,
                    "{\n  \"name\": \"Game.Features\",\n  \"rootNamespace\": \"Game.Features\",\n  \"references\": [\n    \"Game.Core\",\n    \"HCGF.Kernel\",\n    \"HCGF.Contracts\",\n    \"HCGF.UI\",\n    \"UniTask\",\n    \"UnityEngine.UI\",\n    \"Unity.TextMeshPro\"\n  ],\n  \"noEngineReferences\": false\n}\n",
                    Utf8NoBom);
                createdFiles.Add("Assets/Game/Features/Game.Features.asmdef");
            }

            var bootAsm = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Game.Bootstrap.asmdef");
            if (!File.Exists(bootAsm))
            {
                File.WriteAllText(bootAsm,
                    "{\n  \"name\": \"Game.Bootstrap\",\n  \"rootNamespace\": \"Game.Bootstrap\",\n  \"references\": [\n    \"Game.Core\",\n    \"Game.Features\",\n    \"HCGF.Kernel\",\n    \"HCGF.Contracts\",\n    \"HCGF.Runtime\",\n    \"UniTask\",\n    \"VContainer\"\n  ],\n  \"noEngineReferences\": false\n}\n",
                    Utf8NoBom);
                createdFiles.Add("Assets/Game/Bootstrap/Game.Bootstrap.asmdef");
            }

            var gameScopePath = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "GameScope.cs");
            if (!File.Exists(gameScopePath))
            {
                File.WriteAllText(gameScopePath, BuildStarterGameScopeTemplate(), Utf8NoBom);
                createdFiles.Add("Assets/Game/Bootstrap/GameScope.cs");
            }
        }

        private static string BuildStarterGameScopeTemplate()
        {
            return @"#if UNITY_5_3_OR_NEWER
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Generated;
using HCGF.Runtime.Bootstrap;
using VContainer;

namespace Game.Bootstrap
{
    /// <summary>
    /// Minimal v2 composition root. All [HcgfSave], [HcgfFeature], and [HcgfWindow] types
    /// are auto-wired by HcgfGeneratedBootstrap.InstallAll without editing this file.
    /// </summary>
    public sealed class GameScope : HcgfGameScope
    {
        protected override void InstallBootstrap(IServiceRegistrar registrar, IModuleInstallContext context)
            => HcgfGeneratedBootstrap.InstallAll(registrar, context);

        protected override HcgfBootMetadata GetBootMetadata() => new HcgfBootMetadata
        {
            RegisteredModuleIds = HcgfGeneratedBootstrap.RegisteredModuleIds,
            DeactivatedModuleIds = HcgfGeneratedBootstrap.DeactivatedModuleIds,
            ProvidedCapabilities = HcgfGeneratedBootstrap.ProvidedCapabilities
        };

        protected override UniTask OnFirstInteractiveAsync(IObjectResolver resolver, CancellationToken ct)
            => UniTask.CompletedTask;
    }
}
#endif
";
        }

        private static void CopyDirectory(string srcDir, string dstDir, string projectRoot, List<string> createdFiles)
        {
            Directory.CreateDirectory(dstDir);
            foreach (var file in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
            {
                var relInSrc = FileOwnershipClassifier.GetRelativePathCompat(srcDir, file);
                var dst = Path.Combine(dstDir, relInSrc);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(file, dst, overwrite: false);
                createdFiles.Add(FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, dst)));
            }
        }
    }
}
