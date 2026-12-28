using System.Collections;
using HCGF.Contracts.Lifecycle;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using Game.Features.Stages;
using Game.Features.Stages.Contracts;
using HCGF.Contracts.Platform;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;

namespace Game.Tests.PlayMode
{
    public sealed partial class OrbitMergePlayModeTests
    {
        [UnityTest]
        public IEnumerator Duel_WinOnce_Restart_AndReturn_ThroughHud()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var scope = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = scope.Container.Resolve<OrbitMergeBootEntry>();
            for (var i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            yield return null;
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            string Mark(int index) => view.CellButton(index).GetComponent<TMPro.TMP_Text>().text;
            var before = view.RenderedStatsText;
            Click(view.ModeButton);
            StringAssert.Contains("You play X", view.RenderedStatusText);
            Assert.AreEqual("+", Mark(1));
            Click(view.CellButton(1));
            Assert.AreEqual("X", Mark(1));
            Assert.AreEqual("O", Mark(5));
            Click(view.CellButton(2));
            Assert.AreEqual("O", Mark(0));
            Click(view.CellButton(3));
            StringAssert.Contains("You win", view.RenderedStatusText);
            for (var i = 0; i < 16; i++) Assert.IsFalse(view.CellButton(i).interactable);
            Click(view.MergeButton);
            Assert.AreEqual("+", Mark(3));
            Assert.IsTrue(view.CellButton(3).interactable);
            Click(view.ModeButton);
            Assert.AreEqual(before, view.RenderedStatsText);
            Click(view.LiveButton);
            StringAssert.Contains("Quest 1/2", view.RenderedStatsText);
            StringAssert.Contains("XP 50 ", view.RenderedStatsText);
            Click(view.LiveButton);
            Click(view.ModeButton);
            Assert.AreEqual("+", Mark(5));
            Click(view.ModeButton);
            Click(view.LiveButton);
            StringAssert.Contains("Quest 1/2", view.RenderedStatsText);
        }

        [Test]
        public void Duel_BlocksLine_ThenWinsAcrossDiagonal()
        {
            var board = new Game.Core.LineDuel();
            Assert.IsFalse(board.Play(-1));
            Assert.IsTrue(board.Play(0));
            Assert.AreEqual(2, board[5]);
            Assert.IsFalse(board.Play(5));
            Assert.AreEqual(2, board.Moves);
            Assert.IsTrue(board.Play(1));
            Assert.AreEqual(2, board[2], "AI must block the top row");
            Assert.IsTrue(board.Play(3));
            Assert.AreEqual(2, board[8]);
            Assert.AreEqual(2, board.Winner);
            Assert.IsFalse(board.Play(9));
            Assert.AreEqual(6, board.Moves);
        }

        [Test]
        public void Meteor_AllSectors_RequireTwelveHitsAndLockAtCompletion()
        {
            for (var sector = 1; sector <= 4; sector++)
            {
                var defense = new Game.Core.MeteorDefense(sector);
                Assert.IsFalse(defense.Fire(0));
                Assert.IsFalse(defense.Fire(16));
                foreach (var lane in new[] { 0,0,1, 1,1,2, 2,2,3, 3,3,0 })
                    Assert.IsTrue(defense.Fire(12 + (lane + sector - 1) % 4));
                Assert.AreEqual(12, defense.Shots);
                Assert.IsTrue(defense.Won && defense.Finished);
                Assert.IsFalse(defense.Fire(12));
            }
        }

        [Test]
        public void Meteor_EachConfiguredIntervalIsPlayable()
        {
            for (var interval = 2; interval <= 6; interval++)
            {
                var board = new Game.Core.MeteorDefense(1, interval);
                for (var shot = 0; shot < 24 && !board.Finished; shot++)
                {
                    Assert.AreEqual(interval - shot % interval, board.UntilDrop);
                    var lane = 0;
                    for (int i = 11; i >= 0; i--)
                    {
                        if (board[i] == 0) continue;
                        lane = i % 4;
                        break;
                    }
                    Assert.IsTrue(board.Fire(12 + lane));
                }
                Assert.IsTrue(board.Won, "Interval " + interval);
            }
        }

        [UnityTest]
        public IEnumerator Summit_Routes_Exclusion_Fog_Budget_AndRetry()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var baseline = view.RenderedStatsText;
            var ledger = HCGF.Contracts.Debug.HcgfLiveDiagnosticsBridge.QueryEconomyLedger;
            Assert.NotNull(ledger);
            void Tap(int i) => Click(view.CellButton(i));
            void Stats(string text) => StringAssert.Contains(text, view.RenderedStatsText);
            void Message(string text) => StringAssert.Contains(text, view.RenderedStatusText);
            Click(view.LiveButton);
            Click(view.ToggleLangButton);
            Click(view.QueueButton);
            Stats("Height 0/15   Rope 3   Flare 1");
            Tap(8); Message("Fog:flare locked");
            Assert.IsFalse(view.CellButton(13).interactable);
            Tap(4); Tap(0); Tap(13);
            Stats("Height 1/15   Rope 3   Flare 1");
            foreach (int old in new[] { 0, 4, 8, 13 }) Assert.IsFalse(view.CellButton(old).interactable);
            Tap(9); Tap(13); Tap(10); Message("insufficient_balance");
            Stats("Height 4/15   Rope 3   Flare 0");
            Tap(2); Tap(13); Tap(3); Tap(13);
            Message("Short of summit");
            Tap(15);
            for (int camp = 0; camp < 4; camp++)
            {
                if (camp == 3) { Tap(7); Message("insufficient_balance"); }
                Tap(12); Message("best possible 15");
                Tap(13);
            }
            Stats("Height 15/15   Rope 0   Flare 0   Camps 4/4");
            Message("Summit reached");

            // Exercise all 3^4 routes through the HUD, including the first blocked step.
            int wins = 0, complete = 0;
            int[] gains = { 1, 1, 1, 1, 2, 4, 3, 5, 5, 3, 6, 7 };
            int[] ropeCosts = { 1, 2, 1, 2 };
            for (int route = 0; route < 81; route++)
            {
                Tap(15);
                int height = 0, rope = 3, flare = 1, digits = route;
                for (int camp = 0; camp < 4; camp++, digits /= 3)
                {
                    int row = digits % 3;
                    Tap(camp + row * 4);
                    if ((row == 2 && (camp == 0 || flare == 0)) || (row == 1 && rope < ropeCosts[camp]))
                    {
                        Assert.IsFalse(view.CellButton(13).interactable);
                        Stats($"Height {height}/15   Rope {rope}   Flare {flare}   Camps {camp}/4");
                        break;
                    }
                    if (row == 1) rope -= ropeCosts[camp];
                    if (row == 2) flare--;
                    height += gains[camp + row * 4];
                    Tap(13);
                    Stats($"Height {height}/15   Rope {rope}   Flare {flare}   Camps {camp + 1}/4");
                    if (camp != 3) continue;
                    complete++;
                    if (height >= 15) wins++;
                    Message(height >= 15 ? "Summit reached" : "Short of summit");
                }
                if (route % 9 == 8) yield return null;
            }
            Assert.AreEqual(1, wins);
            Assert.AreEqual(30, complete);
            void Mode() => Click(view.ConsentButton);
            void Free() => Click(view.InterstitialButton);
            void Video() => Click(view.RewardedAdButton);
            void Shop() => Click(view.BuyNoAdsButton);
            Tap(15);
            Video(); Message("ad_not_ready");
            Shop(); Message("iap_not_ready");
            Mode(); Message("ad cancels");
            Video(); Video(); Message("Sim: Cancelled");
            Shop(); Shop(); Message("Sim: Rejected");
            Stats("Rope 3");
            Mode(); Message("store ready");
            Shop(); Message("500 gems");
            Mode(); Shop(); Message("iap_not_ready");
            Free(); Free(); Message("Supply +1");
            Shop(); Message("already taken");
            Stats("Rope 4");
            Tap(15);
            Mode(); Mode();
            Free(); Video(); Message("Tap Sim Ad again");
            Stats("Rope 3");
            Video(); Message("Supply +2");
            Free(); Message("already taken");
            Stats("Rope 5");
            Tap(15);
            Mode(); Mode();
            Shop(); Shop(); Message("Supply +3");
            Shop(); Message("already taken");
            Video(); Message("already taken");
            Stats("Rope 6");
            Tap(12); Message("best possible 17");
            foreach (int index in new[] { 4, 5, 10, 7 }) { Tap(index); Tap(13); }
            Stats("Height 17/15   Rope 1   Flare 0   Camps 4/4");
            Message("Summit reached");
            Debug.Log("[OrbitMerge] Summit supply denied, cancelled, declined, +1/+2/+3, exclusive and 17 high");
            Click(view.MergeButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
            Assert.AreSame(ledger, HCGF.Contracts.Debug.HcgfLiveDiagnosticsBridge.QueryEconomyLedger,
                "Closing a private expedition must not disconnect the main economy inspector");
        }

        [UnityTest]
        public IEnumerator Prism_Mirrors_BurstThrottle_And_Three_Stages()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var buzz = services.Resolve<IHapticsService>();
            var baseline = view.RenderedStatsText;
            void Tap(params int[] cells) { foreach (var i in cells) Click(view.CellButton(i)); }
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.NewsButton);
            StringAssert.Contains("Stage 1/3", view.RenderedStatsText);
            Assert.IsFalse(view.CellButton(1).interactable);
            Tap(0,0);
            StringAssert.Contains("Out of shots", view.RenderedStatusText);
            Assert.IsFalse(view.CellButton(0).interactable);
            Click(view.MergeButton);
            var enabled = buzz.Enabled;
            if (enabled) Click(view.VibrationButton);
            Tap(2,11,0);
            StringAssert.Contains("Hits 3   Buzz 0/4", view.RenderedStatsText);
            StringAssert.Contains("Beam complete", view.RenderedStatusText);
            Click(view.MergeButton);
            Click(view.VibrationButton);
            yield return new WaitForSecondsRealtime(0.1f);
            Tap(1,9,10,0);
            StringAssert.Contains("Hits 5   Buzz 1/6", view.RenderedStatsText);
            Click(view.MergeButton);
            Tap(3,11,13,0);
            StringAssert.Contains("Miss", view.RenderedStatusText);
            yield return new WaitForSecondsRealtime(0.1f);
            Tap(4,9,0);
            StringAssert.Contains("Hits 8   Buzz 1/9", view.RenderedStatsText);
            StringAssert.Contains("Beam complete", view.RenderedStatusText);
            Click(view.MergeButton);
            StringAssert.Contains("Stage 1/3", view.RenderedStatsText);
            if (!enabled) Click(view.VibrationButton);
            Click(view.LiveButton); Click(view.LiveButton);
            Assert.AreEqual(baseline, view.RenderedStatsText);
        }

        [Test]
        public void Prism_AllMirrorLayouts_HaveOneSolutionPerStage()
        {
            for (int stage = 1; stage <= 3; stage++)
            {
                int solutions = 0, count = 1 << (stage * 2 + 1);
                for (int mask = 0; mask < count; mask++)
                {
                    var board = new Game.Core.PrismRound(stage);
                    int bit = 1;
                    for (int i = 0; i < 16; i++)
                    {
                        if (board[i] != Game.Core.PrismRound.Slash && board[i] != Game.Core.PrismRound.Backslash) continue;
                        if ((mask & bit) != 0) Assert.IsTrue(board.Rotate(i));
                        bit <<= 1;
                    }
                    Assert.AreEqual(count, bit);
                    Assert.IsTrue(board.Fire());
                    Assert.LessOrEqual(board.Collected, board.Total);
                    if (board.Won) solutions++;
                    else Assert.IsTrue(board.Fire());
                    Assert.IsTrue(board.Finished);
                    Assert.IsFalse(board.Fire());
                    Assert.IsFalse(board.Rotate(3));
                }
                Assert.AreEqual(1, solutions);
            }
        }

        [UnityTest]
        public IEnumerator Pulse_Chain_Loss_Retry_And_Three_Stages()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            void Tap(params int[] cells) { foreach (var i in cells) Click(view.CellButton(i)); }
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.InboxButton);
            StringAssert.Contains("Stage 1/3   Shots 2", view.RenderedStatsText);
            Tap(0,1);
            StringAssert.Contains("Out of shots", view.RenderedStatusText);
            Click(view.MergeButton);
            Tap(2);
            Assert.IsFalse(view.CellButton(2).interactable);
            Tap(7);
            StringAssert.Contains("Cleared!", view.RenderedStatusText);
            StringAssert.Contains("earlier", view.RenderedStatusText);
            Click(view.MergeButton);
            Tap(0,0,2);
            StringAssert.Contains("Stage 2/3   Shots 0   Left 0", view.RenderedStatsText);
            Click(view.MergeButton);
            Tap(0,0,1,12);
            StringAssert.Contains("Stage 3/3   Shots 0   Left 0", view.RenderedStatsText);
            Click(view.MergeButton);
            StringAssert.Contains("Stage 1/3   Shots 2   Left 16", view.RenderedStatsText);
            Click(view.LiveButton); Click(view.LiveButton);
            StringAssert.Contains("Score:", view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator Stages_Switch_Clears_Action_And_Resets_The_Previous_Game()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var game = services.Resolve<OrbitMergeUseCase>();
            string ActionText() => view.MergeButton.GetComponentInChildren<TMPro.TMP_Text>().text;
            string Cell(int i) => view.CellButton(i).GetComponent<TMPro.TMP_Text>().text;
            game.SelectMode(Game.Core.BoardMode.Pulse);
            Click(view.CellButton(2));
            Click(view.CellButton(7));
            Assert.AreEqual("Next Stage", ActionText());
            Assert.AreEqual(".", Cell(0));
            game.SelectMode(Game.Core.BoardMode.Prism);
            Assert.AreEqual("Retry", ActionText());
            Assert.AreEqual("Fire", Cell(0));
            Assert.IsTrue(view.CellButton(0).interactable);
            StringAssert.Contains("Buzz -", view.RenderedStatsText);
            game.SelectMode(Game.Core.BoardMode.Pulse);
            Assert.AreEqual("Retry", ActionText());
            StringAssert.Contains("Stage 1/3   Shots 2   Left 16", view.RenderedStatsText);
            Assert.AreNotEqual(".", Cell(0));
            Assert.IsTrue(view.CellButton(0).interactable);
            game.SelectMode(Game.Core.BoardMode.Merge);
            Assert.AreEqual("Merge Pair", ActionText());
        }

        [Test]
        public void Pulse_Exhaustive_Budget_And_Ring_History()
        {
            for (int stage = 1; stage <= 3; stage++)
            {
                int wins = 0;
                for (int path = 0; path < (1 << (4 * (stage + 1))); path++)
                {
                    var round = new Game.Core.PulseRound(stage);
                    int before = 16;
                    for (int step = 0; step <= stage; step++)
                    {
                        int cell = (path >> (4 * step)) & 15;
                        if (!round.Tap(cell)) break;
                        if (round.Left + round.Chain != before || round.RecentCount + round.Dropped != round.Chain ||
                            round.RecentCount > 4 || round.Shots != stage - step)
                            Assert.Fail($"Pulse stage {stage} path {path} step {step}");
                        for (int i = 0; i < round.RecentCount; i++)
                            if (round[round.Recent(i)] != 0) Assert.Fail("Unspent fuse in burst history");
                        before = round.Left;
                        if (!round.Won) continue;
                        if (round.Shots > 0) Assert.Fail("Unexpected shortcut");
                        wins++;
                    }
                }
                Assert.Greater(wins, 0);
            }
        }

        [UnityTest]
        public IEnumerator RailYard_QueuedShipments_AndOwnerSwitch()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var boot = services.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var session = services.Resolve<IPlayerSession>();
            var owner = session.Current;
            void Tap(params int[] cells) { foreach (int index in cells) Click(view.CellButton(index)); }
            void Status(string expected) => StringAssert.Contains(expected, view.RenderedStatusText);
            void Stats(string expected) => StringAssert.Contains(expected, view.RenderedStatsText);
            Click(view.LiveButton); Click(view.BuyNoAdsButton); Click(view.QueueButton);
            Stats("A L1   Orders ABCD   Moves 2"); Status("Listeners 1   Canceled 0   Pending 7");
            Tap(4,12); Status("Select the first order");
            Tap(4,9,11,11,9); Status("Blocked");
            Tap(15); Status("Listeners 1   Canceled 1   Pending 7");
            Tap(4,11,14,8,12); Status("Sent 1   Listeners 1   Errors 2   Pending 5");
            Tap(13); Stats("B L1   Orders ABCD"); Status("Listeners 1   Canceled 1   Pending 7");
            for (int i = 0; i < 9; i++)
            {
                Tap(13);
                Status("Listeners 1   Canceled 1   Pending 7");
            }
            yield return null;
            Stats("A L1   Orders ABCD");
            Tap(4,11,8,12,11,12,9,12,10,12); Status("Delivered! Tap Next   Pending 0");
            Tap(15); Stats("A L2   Orders ACBDABCD   Moves 3");
            Tap(0,11,4,7,8,12,3,12,7,12,11,12,5,12,6,8);
            Stats("Orders BCD   Moves 0");
            Tap(10,12,8,12,9,12); Status("All eight delivered!   Pending 0");
            Tap(15); Click(view.MergeButton);
            yield return null;
            Assert.IsTrue(session.IsCurrent(owner));
        }

        [UnityTest]
        public IEnumerator Forge_Rollback_Stop_Defeat_ThreeWins_AndExit()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            Click(view.LiveButton);
            Click(view.ConsentButton);
            yield return null;

            const int charge = 8, cut = 9, shield = 10, fire = 11;
            void Tap(int i) => Click(view.CellButton(i));
            void Stats(string value) => StringAssert.Contains(value, view.RenderedStatsText);
            void StartTurn(int a, int b, int c)
            {
                Tap(a); Tap(b); Tap(c); Tap(14);
                StringAssert.StartsWith("Casting", view.RenderedStatusText);
            }
            IEnumerator FinishTurn()
            {
                float until = Time.realtimeSinceStartup + 6;
                while (view.RenderedStatusText.StartsWith("Casting") && Time.realtimeSinceStartup < until)
                    yield return null;
                StringAssert.DoesNotContain("Casting", view.RenderedStatusText);
            }

            const string initial = "Boss 1/3   HP 18   You 8   Energy 1";
            string Label(int index) => view.CellButton(index).GetComponentInChildren<TMPro.TMP_Text>().text;
            void CheckRollback(string message, string first, string second, string third)
            {
                StringAssert.Contains(message, view.RenderedStatusText);
                Stats(initial + "   Block 0");
                Assert.AreEqual("Hit 4", Label(7));
                CollectionAssert.AreEqual(new[] { first, second, third }, new[] { Label(4), Label(5), Label(6) });
            }

            // Fail in each slot. No partial attack, shield or queued counter may survive.
            Stats(initial);
            StartTurn(fire, charge, shield);
            yield return FinishTurn();
            CheckRollback("Turn undone", "Fire", "Charge", "Shield");
            Tap(13);
            StartTurn(shield, fire, charge);
            yield return FinishTurn();
            CheckRollback("Turn undone", "Shield", "Fire", "Charge");
            Tap(13);
            StartTurn(charge, fire, fire);
            yield return FinishTurn();
            CheckRollback("Turn undone", "Charge", "Fire", "Fire");
            Tap(12); Tap(shield);

            // Replay the retained plan. Busy inputs must not enqueue a second turn.
            foreach (var move in new[] { "Charge", "Fire", "Shield" })
            {
                Tap(14);
                float deadline = Time.realtimeSinceStartup + 4;
                string casting = "Casting " + move;
                while (!view.RenderedStatusText.StartsWith(casting) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                StringAssert.StartsWith(casting, view.RenderedStatusText);
                if (move == "Fire") Stats("Energy 3");
                if (move == "Shield") Stats("HP 8   You 8   Energy 0");
                Tap(13); Tap(14); Tap(15);
                yield return FinishTurn();
                CheckRollback("cancelled", "Charge", "Fire", "Shield");
            }
            Tap(13);
            for (int i = 0; i < 2; i++)
            {
                StartTurn(charge, charge, charge);
                yield return FinishTurn();
            }
            StringAssert.Contains("Defeat", view.RenderedStatusText);
            Click(view.MergeButton);
            Stats(initial);
            for (int stage = 1; stage <= 3; stage++)
            {
                StartTurn(charge, fire, shield);
                yield return FinishTurn();
                Stats($"Boss {stage}/3   HP {2 + stage * 6}   You {(stage == 3 ? 7 : 8)}   Energy 0");
                if (stage == 1) StartTurn(charge, charge, fire);
                else
                {
                    if (stage == 2) StartTurn(charge, shield, cut);
                    else StartTurn(charge, charge, shield);
                    yield return FinishTurn();
                    Stats(stage == 2 ? "HP 10   You 5   Energy 1" : "HP 20   You 3   Energy 4");
                    if (stage == 2) StartTurn(charge, fire, shield);
                    else StartTurn(fire, charge, fire);
                }
                yield return FinishTurn();
                StringAssert.Contains("Win! Quest +1", view.RenderedStatusText);
                Assert.IsFalse(view.CellButton(14).IsInteractable());
                Click(view.MergeButton);
            }
            Stats(initial);
            StartTurn(charge, fire, shield);
            Click(view.LiveButton);
            yield return new WaitForSecondsRealtime(1.3f);
            Stats("Quest 3/2   XP 150   Event 3");
        }

        [UnityTest]
        public IEnumerator Beacon_RealFrameTimeout_Pause_Restart_Win_AndExit()
        {
            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var root = Object.FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            for (int i = 0; i < 120 && !boot.CommercialReadyReached; i++) yield return null;
            Assert.IsTrue(boot.CommercialReadyReached);
            var bridge = root.GetComponent<HCGF.Runtime.Lifecycle.ApplicationLifecycleBridge>();
            var clock = root.Container.Resolve<HCGF.Contracts.Time.ITimerService>();
            var view = Object.FindObjectOfType<OrbitMergeHudViewBehaviour>();
            yield return null;
            int baseline = clock.ActiveCount;
            Click(view.LiveButton);
            Click(view.InterstitialButton);
            yield return null;
            StringAssert.Contains("Lives 3", view.RenderedStatsText);
            Assert.AreEqual(baseline + 1, clock.ActiveCount);
            var events = root.Container.Resolve<IEventBus>();
            bridge.TreatFocusLossAsPause = true;
            events.Publish(new PlatformVisibilityEvent(true));
            bridge.TriggerPause(true);
            bridge.SendMessage("OnApplicationFocus", false);
            bridge.TriggerPause(false);
            events.Publish(new PlatformVisibilityEvent(false));
            Assert.IsTrue(bridge.IsPaused, "Focus has not returned");
            bridge.SendMessage("OnApplicationFocus", true);
            Assert.IsFalse(bridge.IsPaused);
            events.Publish(new PlatformVisibilityEvent(true));
            bridge.SendMessage("OnApplicationFocus", false);
            bridge.SendMessage("OnApplicationFocus", true);
            Assert.IsTrue(bridge.IsPaused, "SDK still reports hidden");
            events.Publish(new PlatformVisibilityEvent(false));
            Assert.IsFalse(bridge.IsPaused);
            bridge.TreatFocusLossAsPause = false;
            clock.Tick(5, 5);
            StringAssert.Contains("Paused", view.RenderedStatsText);
            Assert.IsFalse(view.CellButton(0).IsInteractable());
            Click(view.UndoButton);
            yield return new WaitForSeconds(4.1f);
            StringAssert.Contains("Lives 2", view.RenderedStatsText);
            StringAssert.Contains("Timeout", view.RenderedStatusText);
            Click(view.CellButton(15));
            Click(view.CellButton(15));
            StringAssert.Contains("Signal lost", view.RenderedStatusText);
            Assert.AreEqual(baseline, clock.ActiveCount);
            Click(view.MergeButton);
            Click(view.UndoButton);
            Click(view.MergeButton);
            Assert.AreEqual(baseline + 1, clock.ActiveCount);
            foreach (int cell in new[] {0, 1, 2, 3, 7, 11, 15, 14}) Click(view.CellButton(cell));
            StringAssert.Contains("Signal locked", view.RenderedStatusText);
            StringAssert.Contains("Hits 8/8", view.RenderedStatsText);
            Assert.IsFalse(view.CellButton(14).IsInteractable());
            Assert.AreEqual(baseline, clock.ActiveCount);
            Click(view.MergeButton);
            Click(view.LiveButton);
            Assert.AreEqual(baseline, clock.ActiveCount);
            clock.Tick(10, 10);
            StringAssert.Contains("Quest 1/2", view.RenderedStatsText);
        }

        [UnityTest]
        public IEnumerator StageGames_RejectMissingFeedbackAndIgnoreInputBeforeStart()
        {
            Assert.Throws<System.ArgumentNullException>(() => new MemoryUseCase(null));
            Assert.Throws<System.ArgumentNullException>(() => new LightsUseCase(null));
            Assert.Throws<System.ArgumentNullException>(() => new PulseUseCase(null));
            Assert.Throws<System.ArgumentNullException>(() => new PrismUseCase(null));

            yield return SceneManager.LoadSceneAsync("OrbitMergeFlagship", LoadSceneMode.Single);
            var services = Object.FindObjectOfType<OrbitMergeLifetimeScope>().Container;
            var haptics = services.Resolve<IHapticsService>();
            var games = new IStageGame[]
            {
                new MemoryUseCase(haptics),
                new LightsUseCase(haptics),
                new PulseUseCase(haptics),
                new PrismUseCase(haptics)
            };
            foreach (var game in games)
            {
                Assert.IsFalse(game.Tap(0));
                game.StartRound();
                Assert.IsFalse(game.Finished);
                Assert.IsNotEmpty(game.Status);
            }
        }
    }
}
