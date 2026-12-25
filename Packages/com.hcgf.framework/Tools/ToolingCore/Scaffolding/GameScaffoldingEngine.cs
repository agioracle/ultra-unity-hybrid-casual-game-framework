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
        Custom = 4
    }

    public sealed class CreateGameRequest
    {
        public string GameId { get; set; } = "com.studio.game";
        public string DisplayName { get; set; } = "New HCGF Game";
        public GamePresetKind Preset { get; set; } = GamePresetKind.Casual;
        public ConfigSourceKind ConfigSource { get; set; } = ConfigSourceKind.Json;
        public List<string> CustomModules { get; set; } = new List<string>();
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
                case GamePresetKind.Casual:
                    mods.AddRange(new[] { "hcgf.config", "hcgf.ui", "hcgf.audio", "hcgf.feedback" });
                    break;
                case GamePresetKind.Iaa:
                    mods.AddRange(new[] { "hcgf.config", "hcgf.ui", "hcgf.audio", "hcgf.feedback", "hcgf.commerce.ads" });
                    break;
                case GamePresetKind.Hybrid:
                    mods.AddRange(new[] { "hcgf.config", "hcgf.ui", "hcgf.audio", "hcgf.feedback", "hcgf.commerce.ads", "hcgf.commerce.iap", "hcgf.commerce.cloud", "hcgf.kit.economy" });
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
        {
            var preview = new CreateGamePreview();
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

            preview.SelectedModules.AddRange(ResolvePresetModules(req.Preset, req.CustomModules));
            preview.PlannedFiles.Add("ProjectSettings/HCGF/game-profile.json");
            preview.PlannedFiles.Add("ProjectSettings/HCGF/game-platforms.json");
            preview.PlannedFiles.Add("ProjectSettings/HCGF/hcgf-lock.json");

            if (req.ConfigSource == ConfigSourceKind.Json)
                preview.PlannedFiles.Add("Sources/ConfigSource/JSON/schema.json");
            else if (req.ConfigSource == ConfigSourceKind.Luban)
                preview.PlannedFiles.Add("Sources/ConfigSource/Luban/luban.conf");

            if (req.Preset == GamePresetKind.Iaa || req.Preset == GamePresetKind.Hybrid)
                preview.Warnings.Add("Commercial presets require real production SDK adapters before Release builds (HCGF003 blocks DevelopmentSimulation providers in Release).");

            if (!string.IsNullOrWhiteSpace(projectRoot) && Directory.Exists(Path.Combine(projectRoot, "Packages")))
            {
                var plan = Modules.ModulePlanEngine.PlanInstall(projectRoot, preview.SelectedModules);
                foreach (var w in plan.Warnings)
                    if (!preview.Warnings.Contains(w)) preview.Warnings.Add(w);
                foreach (var b in plan.Blockers)
                    preview.Warnings.Add("Dependency note: " + b);
            }

            return preview;
        }

        public static ScaffoldResult ApplyCreateGame(string projectRoot, CreateGameRequest req, string templateRoot = null)
        {
            var res = new ScaffoldResult();
            var preview = PreviewCreateGame(projectRoot, req);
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
            if (req.ConfigSource == ConfigSourceKind.Json)
            {
                var src = Path.Combine(tplRoot, "JSON");
                var dst = Path.Combine(projectRoot, "Sources", "ConfigSource", "JSON");
                if (Directory.Exists(src)) CopyDirectory(src, dst, projectRoot, res.CreatedFiles);
            }
            else if (req.ConfigSource == ConfigSourceKind.Luban)
            {
                var src = Path.Combine(tplRoot, "Luban");
                var dst = Path.Combine(projectRoot, "Sources", "ConfigSource", "Luban");
                if (Directory.Exists(src)) CopyDirectory(src, dst, projectRoot, res.CreatedFiles);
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

            // Wire Game.Bootstrap.asmdef references for the chosen preset/custom modules when present
            var bootstrapAsm = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Game.Bootstrap.asmdef");
            if (File.Exists(bootstrapAsm))
            {
                var catalog = Modules.ModuleCatalogDiscovery.Discover(projectRoot);
                var asmRefs = new List<string>();
                foreach (var modId in preview.SelectedModules)
                {
                    var entry = catalog.Modules.FirstOrDefault(m => string.Equals(m.Id, modId, StringComparison.Ordinal));
                    if (entry != null && !string.IsNullOrEmpty(entry.AssemblyName) && !asmRefs.Contains(entry.AssemblyName))
                        asmRefs.Add(entry.AssemblyName);
                }
                if (asmRefs.Count > 0)
                {
                    Modules.TransactionalPlanExecutor.UpdateBootstrapAsmdef(projectRoot, asmRefs, new List<string>());
                    res.CreatedFiles.Add("Assets/Game/Bootstrap/Game.Bootstrap.asmdef");
                }
            }

            var compPath = Path.Combine(projectRoot, "Assets", "Game", "Bootstrap", "Generated", "CompositionSelection.g.cs");
            if (!File.Exists(compPath))
            {
                var compSb = new StringBuilder();
                compSb.AppendLine("// <auto-generated by HCGF.Tooling.Core - DO NOT EDIT MANUALLY />");
                compSb.AppendLine("using HCGF.Contracts.Modules;");
                compSb.AppendLine();
                compSb.AppendLine("[assembly: HcgfBootstrapAssembly]");
                // IAA preset shares HCGF.Commerce assembly with IAP/Cloud -> explicitly deactivate unused IAP & Cloud modules
                if (req.Preset == GamePresetKind.Iaa)
                {
                    compSb.AppendLine("[assembly: HcgfDeactivateModule(\"hcgf.commerce.iap\")]");
                    compSb.AppendLine("[assembly: HcgfDeactivateModule(\"hcgf.commerce.cloud\")]");
                }
                File.WriteAllText(compPath, compSb.ToString(), Utf8NoBom);
                res.CreatedFiles.Add("Assets/Game/Bootstrap/Generated/CompositionSelection.g.cs");
            }

            ProjectLockManager.GenerateAndWriteAll(projectRoot, profile, platforms);
            res.CreatedFiles.Add("ProjectSettings/HCGF/game-profile.json");
            res.CreatedFiles.Add("ProjectSettings/HCGF/game-platforms.json");
            res.CreatedFiles.Add("ProjectSettings/HCGF/hcgf-lock.json");

            res.Succeeded = true;
            return res;
        }

        public static ScaffoldResult CreateFeature(string projectRoot, string featureName, bool withUiWindow = true, string uiLayer = "Popup")
        {
            var res = new ScaffoldResult();
            if (string.IsNullOrWhiteSpace(featureName) || !PascalRegex.IsMatch(featureName))
            {
                res.Errors.Add($"Feature name '{featureName}' must be PascalCase alphanumeric (e.g. DailyBonus).");
                return res;
            }

            var featureDir = Path.Combine(projectRoot, "Assets", "Game", "Features", featureName);
            Directory.CreateDirectory(featureDir);

            // 1. L1 UseCase facade (depends strictly on Game.Core + HCGF.Contracts; zero Runtime/VContainer)
            var useCasePath = Path.Combine(featureDir, featureName + "UseCase.cs");
            if (!File.Exists(useCasePath))
            {
                File.WriteAllText(useCasePath, BuildUseCaseTemplate(featureName), Utf8NoBom);
                res.CreatedFiles.Add($"Assets/Game/Features/{featureName}/{featureName}UseCase.cs");
            }

            if (withUiWindow)
            {
                var viewPath = Path.Combine(featureDir, featureName + "View.cs");
                var viewBehaviourPath = Path.Combine(featureDir, featureName + "ViewBehaviour.cs");
                var presenterPath = Path.Combine(featureDir, featureName + "Presenter.cs");
                if (!File.Exists(viewPath))
                {
                    File.WriteAllText(viewPath, BuildViewTemplate(featureName), Utf8NoBom);
                    res.CreatedFiles.Add($"Assets/Game/Features/{featureName}/{featureName}View.cs");
                }
                if (!File.Exists(viewBehaviourPath))
                {
                    File.WriteAllText(viewBehaviourPath, BuildViewBehaviourTemplate(featureName), Utf8NoBom);
                    res.CreatedFiles.Add($"Assets/Game/Features/{featureName}/{featureName}ViewBehaviour.cs");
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
                File.WriteAllText(testPath, BuildFeatureTestTemplate(featureName), Utf8NoBom);
                res.CreatedFiles.Add($"Assets/Game/Tests/PlayMode/{featureName}PlayTests.cs");
            }

            res.Succeeded = true;
            return res;
        }

        private static string BuildUseCaseTemplate(string name)
        {
            return $@"using System;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace Game.Features.{name}
{{
    /// <summary>
    /// L1 feature use-case facade for {name}. Keep domain math in Game.Core and storage commits atomic via ISaveService.
    /// </summary>
    public sealed class {name}UseCase
    {{
        private readonly ISaveService _save;

        public {name}UseCase(ISaveService save)
        {{
            _save = save ?? throw new ArgumentNullException(nameof(save));
        }}

        public OperationResult Execute(OperationId operationId)
        {{
            if (!operationId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            return OperationResult.Completed(operationId.Value);
        }}
    }}
}}
";
        }

        private static string BuildViewTemplate(string name)
        {
            return $@"using HCGF.Contracts.UI;

namespace Game.Features.{name}
{{
    public interface I{name}View : IWindowView
    {{
        void RenderTitle(string title);
    }}
}}
";
        }

        private static string BuildViewBehaviourTemplate(string name)
        {
            return $@"#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.UI;

namespace Game.Features.{name}
{{
    /// <summary>
    /// Passive uGUI View component for {name}. Keep business logic in {name}UseCase and {name}Presenter.
    /// </summary>
    [RequireComponent(typeof(Canvas), typeof(CanvasGroup))]
    public sealed class {name}ViewBehaviour : MonoBehaviour, I{name}View
    {{
        [SerializeField] private Text _titleText;
        private Canvas _canvas;
        private CanvasGroup _group;

        public void RenderTitle(string title)
        {{
            if (_titleText != null) _titleText.text = title ?? string.Empty;
        }}

        public void SetVisible(bool visible)
        {{
            if (_canvas == null) _canvas = GetComponent<Canvas>();
            if (_group == null) _group = GetComponent<CanvasGroup>();
            if (_canvas != null) _canvas.enabled = visible;
            if (_group != null)
            {{
                _group.alpha = visible ? 1f : 0f;
                _group.interactable = visible;
                _group.blocksRaycasts = visible;
            }}
        }}

        public void DestroyView()
        {{
            if (this != null && gameObject != null) Destroy(gameObject);
        }}
    }}
}}
#endif
";
        }

        private static string BuildFeatureTestTemplate(string name)
        {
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
        public void {name}UseCase_Executes_WithValidOperationId()
        {{
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope(""com.studio.test"", ""app"", ""p1""));
            var save = new ShardedSaveService(new InMemoryBucketStore(), session, null);
            save.LoadForCurrentSession();

            var useCase = new {name}UseCase(save);
            var op = OperationId.Compose(""{name.ToLowerInvariant()}"", ""1"");
            var result = useCase.Execute(op);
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

namespace Game.Features.{name}
{{
    public readonly struct {name}Args
    {{
        public string Title {{ get; }}
        public {name}Args(string title) => Title = title ?? string.Empty;
    }}

    [HcgfWindow(Layer = UILayer.{uiLayer}, Cache = false, Fullscreen = false, CloseOnBack = true, Address = ""{addr}"")]
    public sealed class {name}Presenter : IWindowPresenter
    {{
        private I{name}View _view;

        public UILayer Layer => UILayer.{uiLayer};
        public bool CacheOnClose => false;
        public bool Fullscreen => false;
        public bool CloseOnBack => true;
        public bool IsOpen {{ get; private set; }}

        public void AttachView(I{name}View view) => _view = view;

        public UniTask OpenInternalAsync(object args, CancellationToken ct)
        {{
            IsOpen = true;
            _view?.SetVisible(true);
            if (args is {name}Args typed)
                _view?.RenderTitle(typed.Title);
            return UniTask.CompletedTask;
        }}

        public void BeginClose() {{ }}

        public void CloseInternal()
        {{
            IsOpen = false;
            _view?.SetVisible(false);
        }}

        public void Dispose() => CloseInternal();
    }}
}}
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
                File.Copy(file, dst, overwrite: true);
                createdFiles.Add(FileOwnershipClassifier.Normalize(FileOwnershipClassifier.GetRelativePathCompat(projectRoot, dst)));
            }
        }
    }
}
