using Game.Core;

namespace Game.Features.SampleMenu
{
    // Source hints are relative to Assets/Game. Each entry opens a screen, never an action.
    internal readonly struct SampleEntry
    {
        internal readonly BoardMode Target;
        internal readonly string Title;
        internal readonly string Source;

        internal SampleEntry(BoardMode target, string title, string source)
        {
            Target = target;
            Title = title;
            Source = source;
        }
    }

    internal readonly struct SampleCategory
    {
        internal readonly string Name;
        internal readonly string Hint;
        internal readonly SampleEntry[] Entries;

        internal SampleCategory(string name, string hint, params SampleEntry[] entries)
        {
            Name = name;
            Hint = hint + "  /  Sources under Assets/Game";
            Entries = entries;
        }
    }

    internal static class SampleCatalog
    {
        internal static readonly SampleCategory[] Categories =
        {
            new SampleCategory("Puzzles", "Pick a puzzle",
                new SampleEntry(BoardMode.Merge, "Orbit Merge  /  Undo and rewards", "Core/OrbitMergeBoard.cs"),
                new SampleEntry(BoardMode.Duel, "Line Duel  /  Utility AI", "Features/Duel/DuelUseCase.cs"),
                new SampleEntry(BoardMode.Memory, "Memory Pairs  /  Seeded deal", "Features/Stages/MemoryUseCase.cs"),
                new SampleEntry(BoardMode.Lights, "Lights Out  /  Toggle a cross", "Features/Stages/LightsUseCase.cs"),
                new SampleEntry(BoardMode.Cargo, "Cargo  /  Push, undo and redo", "Core/PuzzleRounds.cs"),
                new SampleEntry(BoardMode.Prism, "Prism  /  Mirrors and haptics", "Core/PrismRound.cs"),
                new SampleEntry(BoardMode.Pulse, "Pulse  /  Chain reactions", "Core/PulseRound.cs")),
            new SampleCategory("Arcade", "Pick a challenge",
                new SampleEntry(BoardMode.Meteor, "Meteor  /  Configurable waves", "Core/PuzzleRounds.cs"),
                new SampleEntry(BoardMode.Snake, "Snake  /  Reuse body segments", "Core/PuzzleRounds.cs"),
                new SampleEntry(BoardMode.Beacon, "Beacon  /  Timers and pause", "Bootstrap/Gameplay/BeaconSession.cs"),
                new SampleEntry(BoardMode.Forge, "Forge Duel  /  Three commands", "Core/ForgeRound.cs"),
                new SampleEntry(BoardMode.Rail, "Rail Yard  /  Ship an order", "Core/RailYard.cs"),
                new SampleEntry(BoardMode.Summit, "Summit  /  Choose a route", "Features/OrbitMerge/SummitPanel.cs"),
                new SampleEntry(BoardMode.Device, "Number Rush  /  Device features", "Features/OrbitMerge/DevicePanel.cs")),
            new SampleCategory("Systems", "Open a demo",
                new SampleEntry(BoardMode.DebugLab, "Runtime and debug  /  Tap Modules", "Bootstrap/DebugLab.cs"),
                new SampleEntry(BoardMode.Live, "UI  /  Open the popup tour", "Features/OrbitMerge/GuideView.cs"),
                new SampleEntry(BoardMode.Sound, "Audio  /  Cache and release", "Bootstrap/SoundBindings.cs"),
                new SampleEntry(BoardMode.Trail, "Trail  /  Assets and scenes", "Bootstrap/TrailStage.cs"),
                new SampleEntry(BoardMode.Trail, "Slide  /  Tap Slide in Trail", "Core/SlideRound.cs"),
                new SampleEntry(BoardMode.Config, "Config  /  Override Meteor", "Features/OrbitMerge/ConfigPanel.cs"),
                new SampleEntry(BoardMode.Prism, "Haptics  /  Rotate a mirror", "Core/PrismRound.cs")),
            new SampleCategory("Store", "Test purchases only",
                new SampleEntry(BoardMode.Live, "Live Ops  /  Quest, pass and offers", "Features/OrbitMerge/LiveOpsPanel.cs"),
                new SampleEntry(BoardMode.Vault, "Economy  /  A/B wallets", "Bootstrap/VaultLab.cs"),
                new SampleEntry(BoardMode.AdLab, "Ads  /  Simulated outcomes", "Bootstrap/AdLab.cs"),
                new SampleEntry(BoardMode.OrderLab, "IAP  /  Test orders and recovery", "Bootstrap/OrderLab.cs"),
                new SampleEntry(BoardMode.OrderLab, "Fulfillment  /  Tap Mixed", "Bootstrap/OrderLab.cs"),
                new SampleEntry(BoardMode.Summit, "Opportunities  /  Practice gear", "Features/OrbitMerge/SummitPanel.cs")),
            new SampleCategory("Online", "Check service setup",
                new SampleEntry(BoardMode.SaveLab, "Cloud  /  Restore or race", "Bootstrap/CloudRace.cs"),
                new SampleEntry(BoardMode.SessionLab, "Accounts  /  Local switching", "Bootstrap/SessionLab.cs"),
                new SampleEntry(BoardMode.EventLab, "Analytics  /  Local observers", "Bootstrap/EventLab.cs"),
                new SampleEntry(BoardMode.DebugLab, "Server time  /  Tap BFF", "Bootstrap/DebugLab.cs"),
                new SampleEntry(BoardMode.Config, "Remote config  /  Tap Fetch", "Features/OrbitMerge/ConfigPanel.cs"),
                new SampleEntry(BoardMode.SaveLab, "Saves  /  Faults and migration", "Bootstrap/SaveLab.cs"))
        };
    }
}
