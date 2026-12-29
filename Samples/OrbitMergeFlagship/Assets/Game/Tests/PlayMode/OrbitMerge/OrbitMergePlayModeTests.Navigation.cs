using System.Collections;
using System.IO;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.TestTools;
using VContainer;
using Game.Core;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
        [UnityTest]
        public IEnumerator Hud_ReservesMenuClearance_WhenSafeAreaChanges()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var boot = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var hud = (RectTransform)view.transform;
            var safe = (RectTransform)hud.parent;
            var original = safe.sizeDelta;
            var corners = new Vector3[4];
            try
            {
                // Host overlays measured on Nexus 5, SE 2 and 15 Pro, normalized to 1080 wide.
                // Test both full-canvas fallback and a reduced safe area.
                foreach (var (height, clearance) in new[] { (1920, 200), (1800, 180), (2340, 284),
                             (2080, 180), (2520, 300) })
                {
                    safe.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1080);
                    safe.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                    foreach (var button in new[] { view.LiveButton, view.FlushButton, view.MeteorButton,
                                 view.QueueButton, view.NewsButton, view.VibrationButton })
                    {
                        ((RectTransform)button.transform).GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            var point = safe.InverseTransformPoint(corner);
                            Assert.LessOrEqual(point.y, safe.rect.yMax - clearance, button.name);
                            Assert.GreaterOrEqual(point.y, safe.rect.yMin + 36, button.name);
                            Assert.LessOrEqual(Mathf.Abs(point.x), 540, button.name);
                        }
                    }
                }
                Assert.AreEqual(Vector3.one, hud.localScale);
                Assert.AreEqual(Vector2.zero, hud.anchoredPosition);
            }
            finally
            {
                safe.sizeDelta = original;
            }
            yield return null;
            Click(view.LiveButton);
            StringAssert.Contains("Merge", view.LiveButton.GetComponentInChildren<TMPro.TMP_Text>().text);
        }

        [UnityTest]
        public IEnumerator SamplesMenu_CachedPopup_AllRoutes_AndPausedRound()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var ui = services.Resolve<IUIService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var game = services.Resolve<OrbitMergeUseCase>();
            var before = view.RenderedStatsText;
            void Tap(string name)
            {
                var target = GameObject.Find(name);
                Assert.IsNotNull(target, name);
                Click(target.GetComponent<Button>());
            }
            Tap("OpenSamples");
            yield return null; // The popup layer needs a rendered frame to establish raycast depth.
            var popup = GameObject.Find("SamplesMask");
            Assert.IsNotNull(popup);
            string Heading() => GameObject.Find("SamplesTitle0").GetComponent<TMPro.TMP_Text>().text;
            var previous = Heading();
            var cachedTab = GameObject.Find("SamplesTab1").GetComponent<Button>();
            Assert.IsTrue(ui.HandleBackPressed());
            Assert.IsNull(GameObject.Find("SamplesMask"));
            Assert.IsFalse(ui.HandleBackPressed());

            // Simulate a late event on the cached view. The next open must still show page zero.
            cachedTab.onClick.Invoke();
            Tap("OpenSamples");
            yield return null;
            Assert.AreSame(popup, GameObject.Find("SamplesMask"));
            Assert.AreEqual(previous, Heading(), "Closed menu still handled a tab event");
            Tap("SamplesClose");
            cachedTab.onClick.Invoke();

            var tabs = new[] { "Puzzles", "Arcade", "Systems", "Store", "Online" };
            var rowCounts = new[] { 7, 7, 7, 6, 6 };
            IEnumerator Open(int page)
            {
                Tap("OpenSamples");
                yield return null;
                Assert.AreSame(popup, GameObject.Find("SamplesMask"));
                Assert.AreEqual(previous, Heading(), "Cached menu should reopen on the last category");
                var tab = GameObject.Find("SamplesTab" + page);
                Assert.AreEqual(tabs[page], tab.GetComponentInChildren<TMPro.TMP_Text>().text);
                Tap(tab.name);
                yield return null; // A tab switch may reactivate the seventh row.
                previous = Heading();
                var hint = GameObject.Find("SamplesHint").GetComponent<TMPro.TMP_Text>();
                StringAssert.Contains("Assets/Game", hint.text);
                Assert.IsFalse(hint.isTextOverflowing, hint.text);
                Assert.IsNull(GameObject.Find("SamplesItem" + rowCounts[page]), tabs[page]);
            }
            var visited = new System.Collections.Generic.HashSet<Game.Core.BoardMode>();
            var routes = 0;
            for (var page = 0; page < tabs.Length; page++)
            {
                for (var row = 0; row < rowCounts[page]; row++)
                {
                    var expected = ExpectedRoutes[routes];
                    yield return Open(page);
                    var item = GameObject.Find("SamplesItem" + row);
                    Assert.IsNotNull(item, tabs[page] + " row " + row);
                    var source = GameObject.Find("SamplesSource" + row).GetComponent<TMPro.TMP_Text>();
                    Assert.AreEqual(expected.Source, source.text, expected.Title);
                    if (Application.isEditor)
                        Assert.IsTrue(File.Exists(Path.Combine(Application.dataPath, "Game", source.text)), source.text);
                    var title = GameObject.Find("SamplesTitle" + row).GetComponent<TMPro.TMP_Text>();
                    Assert.AreEqual(expected.Title, title.text, tabs[page] + " row " + row);
                    Canvas.ForceUpdateCanvases();
                    Assert.IsFalse(source.isTextOverflowing, source.text);
                    Assert.IsFalse(title.isTextOverflowing, title.text);
                    Click(item.GetComponent<Button>());
                    Assert.IsNull(GameObject.Find("SamplesMask"));
                    Assert.AreEqual(expected.Mode, game.CurrentMode, expected.Title);
                    routes++;
                    visited.Add(game.CurrentMode);
                }
            }
            Assert.AreEqual(ExpectedRoutes.Length, routes);
            CollectionAssert.AreEquivalent(System.Enum.GetValues(typeof(Game.Core.BoardMode)), visited);
            yield return Open(0);
            Tap("SamplesItem0");
            Assert.AreEqual(before, view.RenderedStatsText);
            yield return Open(0);
            Tap("SamplesItem1");
            Click(view.CellButton(1));
            yield return Open(0);
            Tap("SamplesItem1");
            Assert.AreEqual("X", view.CellButton(1).GetComponent<TMPro.TMP_Text>().text);
            yield return Open(1);
            Tap("SamplesItem2");
            Assert.AreEqual(Game.Core.BoardMode.Beacon, game.CurrentMode);
            yield return Open(2);
            Tap("SamplesClose");
            StringAssert.Contains("Paused", view.RenderedStatusText);
            Click(view.UndoButton);
            StringAssert.Contains("Back in play", view.RenderedStatusText);
            yield return Open(0);
            Tap("SamplesItem0");
            Assert.AreEqual(before, view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator PopupProbe_Back_Close_DelayedCompletion_AndReuse()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var ui = services.Resolve<IUIService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            var baseline = view.RenderedStatsText;
            GameObject cached = null;
            for (int i = 0; i < 4; i++)
            {
                Click(view.NewsButton);
                yield return null;
                var pendingMask = GameObject.Find("GuideMask");
                Assert.IsNotNull(pendingMask);
                if (i > 0) Assert.AreSame(cached, pendingMask);
                StringAssert.Contains("Opening...", GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text);
                Assert.AreEqual(2, ui.OpenCount);
                Click(GameObject.Find(i % 2 == 0 ? "GuideNext" : "GuideSkip").GetComponent<Button>());
                yield return null;
                yield return null;
                yield return null;
                if (i == 0) Assert.IsTrue(pendingMask == null, "First incomplete view was not destroyed");
                else Assert.AreSame(cached, GameObject.Find("GuideMask"));
                cached = GameObject.Find("GuideMask");
                StringAssert.Contains("Duplicate blocked. Open canceled.", GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text);
                Assert.AreEqual(2, ui.OpenCount);
                Click(GameObject.Find("GuideNext").GetComponent<Button>());
                yield return null;
                yield return null;
                Assert.AreEqual(1, ui.OpenCount);
                Assert.IsNull(GameObject.Find("GuideMask"));
                Assert.AreEqual(baseline, view.RenderedStatsText);
            }
            Click(view.LiveButton);
            Click(view.RewardedAdButton);
            yield return null;
            Assert.AreSame(cached, GameObject.Find("GuideMask"));
            StringAssert.Contains("01   /   Live Ops", GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text);
            Click(GameObject.Find("GuideSkip").GetComponent<Button>());
            yield return null;
            yield return null;
            Assert.AreEqual(1, ui.OpenCount);
        }

        [UnityTest]
        public IEnumerator PopupTour_Priority_Mask_Back_Skip_AndReopen()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var ui = services.Resolve<IUIService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            Click(view.LiveButton);
            Click(view.RewardedAdButton);
            yield return null;
            string Text() => GameObject.Find("GuideText").GetComponent<TMPro.TMP_Text>().text;
            var next = GameObject.Find("GuideNext").GetComponent<Button>();
            StringAssert.Contains("01   /   Live Ops", Text());
            Assert.AreEqual(2, ui.OpenCount);
            var hits = new System.Collections.Generic.List<RaycastResult>();
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, view.LiveButton.transform.position)
            };
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.AreEqual("GuideMask", hits[0].gameObject.name);
            Click(next);
            yield return null;
            yield return null;
            StringAssert.Contains("02   /   Config Lab", Text());
            Assert.IsTrue(ui.HandleBackPressed());
            yield return null;
            yield return null;
            StringAssert.Contains("03   /   Sound Lab", Text());
            Click(next);
            yield return null;
            Assert.AreEqual(1, ui.OpenCount);
            Assert.IsFalse(ui.HandleBackPressed());
            Click(view.RewardedAdButton);
            yield return null;
            Assert.AreSame(next, GameObject.Find("GuideNext").GetComponent<Button>());
            Click(GameObject.Find("GuideSkip").GetComponent<Button>());
            yield return null;
            yield return null;
            Assert.AreEqual(1, ui.OpenCount);
            Assert.IsNull(GameObject.Find("GuideMask"));
            Click(view.LiveButton);
        }

        [Test]
        public void SamplesMenu_ReportsOverflowBeforeBuildingTheView()
        {
            Game.Features.SampleMenu.SampleMenuView.ValidateCapacity(5, "Puzzles", 7);
            var tabs = Assert.Throws<System.InvalidOperationException>(() =>
                Game.Features.SampleMenu.SampleMenuView.ValidateCapacity(6, "Extra", 1));
            StringAssert.Contains("6 categories", tabs.Message);
            StringAssert.Contains("limit 5", tabs.Message);
            var rows = Assert.Throws<System.InvalidOperationException>(() =>
                Game.Features.SampleMenu.SampleMenuView.ValidateCapacity(5, "Puzzles", 8));
            StringAssert.Contains("Puzzles", rows.Message);
            StringAssert.Contains("8 entries", rows.Message);
            StringAssert.Contains("limit 7", rows.Message);
        }

        // Keep the expected UI order independent of SampleCatalog, including shared destinations.
        private static readonly (BoardMode Mode, string Title, string Source)[] ExpectedRoutes =
        {
            (BoardMode.Merge, "Orbit Merge  /  Undo and rewards", "Core/OrbitMergeBoard.cs"),
            (BoardMode.Duel, "Line Duel  /  Utility AI", "Features/Duel/DuelUseCase.cs"),
            (BoardMode.Memory, "Memory Pairs  /  Seeded deal", "Features/Stages/MemoryUseCase.cs"),
            (BoardMode.Lights, "Lights Out  /  Toggle a cross", "Features/Stages/LightsUseCase.cs"),
            (BoardMode.Cargo, "Cargo  /  Push, undo and redo", "Core/PuzzleRounds.cs"),
            (BoardMode.Prism, "Prism  /  Mirrors and haptics", "Core/PrismRound.cs"),
            (BoardMode.Pulse, "Pulse  /  Chain reactions", "Core/PulseRound.cs"),
            (BoardMode.Meteor, "Meteor  /  Configurable waves", "Core/PuzzleRounds.cs"),
            (BoardMode.Snake, "Snake  /  Reuse body segments", "Core/PuzzleRounds.cs"),
            (BoardMode.Beacon, "Beacon  /  Timers and pause", "Bootstrap/Gameplay/BeaconSession.cs"),
            (BoardMode.Forge, "Forge Duel  /  Three commands", "Core/ForgeRound.cs"),
            (BoardMode.Rail, "Rail Yard  /  Ship an order", "Core/RailYard.cs"),
            (BoardMode.Summit, "Summit  /  Choose a route", "Features/OrbitMerge/SummitPanel.cs"),
            (BoardMode.Device, "Number Rush  /  Device features", "Features/OrbitMerge/DevicePanel.cs"),
            (BoardMode.DebugLab, "Runtime and debug  /  Tap Modules", "Bootstrap/DebugLab.cs"),
            (BoardMode.Live, "UI  /  Open the popup tour", "Features/OrbitMerge/GuideView.cs"),
            (BoardMode.Sound, "Audio  /  Cache and release", "Bootstrap/SoundBindings.cs"),
            (BoardMode.Trail, "Trail  /  Assets and scenes", "Bootstrap/TrailStage.cs"),
            (BoardMode.Trail, "Slide  /  Tap Slide in Trail", "Core/SlideRound.cs"),
            (BoardMode.Config, "Config  /  Override Meteor", "Features/OrbitMerge/ConfigPanel.cs"),
            (BoardMode.Prism, "Haptics  /  Rotate a mirror", "Core/PrismRound.cs"),
            (BoardMode.Live, "Live Ops  /  Quest, pass and offers", "Features/OrbitMerge/LiveOpsPanel.cs"),
            (BoardMode.Vault, "Economy  /  A/B wallets", "Bootstrap/VaultLab.cs"),
            (BoardMode.AdLab, "Ads  /  Simulated outcomes", "Bootstrap/AdLab.cs"),
            (BoardMode.OrderLab, "IAP  /  Test orders and recovery", "Bootstrap/OrderLab.cs"),
            (BoardMode.OrderLab, "Fulfillment  /  Tap Mixed", "Bootstrap/OrderLab.cs"),
            (BoardMode.Summit, "Opportunities  /  Practice gear", "Features/OrbitMerge/SummitPanel.cs"),
            (BoardMode.SaveLab, "Cloud  /  Restore or race", "Bootstrap/CloudRace.cs"),
            (BoardMode.SessionLab, "Accounts  /  Local switching", "Bootstrap/SessionLab.cs"),
            (BoardMode.EventLab, "Analytics  /  Local observers", "Bootstrap/EventLab.cs"),
            (BoardMode.DebugLab, "Server time  /  Tap BFF", "Bootstrap/DebugLab.cs"),
            (BoardMode.Config, "Remote config  /  Tap Fetch", "Features/OrbitMerge/ConfigPanel.cs"),
            (BoardMode.SaveLab, "Saves  /  Faults and migration", "Bootstrap/SaveLab.cs"),
        };
    }
}
