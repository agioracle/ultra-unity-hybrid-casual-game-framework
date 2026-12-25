# Orbit Merge — HCGF Ultra Flagship Reference Sample

This flagship sample exercises all 13 commercial hybrid-casual product capabilities end-to-end:
1. Interactive uGUI Hub, `UIRoot` layers, `RedDotService`, and `PopupQueueService`
2. 4x4 Core Merge Board gameplay
3. 4-Bucket A/B CRC32 `ShardedSaveService`
4. Dual-Ledger (`Free` / `Paid`) Economy + Offline Energy Regen
5. Daily Check-In (`HCGF.Kit.CheckIn`)
6. Quests (`HCGF.Kit.Quest`)
7. Rewarded Ads with persisted `FrozenRewardQuote`
8. Interstitial Ads with `PostRewardedCooldown` and explainable `AdDecisionTrace`
9. Dual-Protocol IAP (`com.hcgf.monetization`) & Cloud Save (`com.hcgf.online`)
10. Permanent `no_ads` Entitlement suppressing Banner & Interstitials
11. Cloud Save CAS & Guest Migration (`CloudSyncService`)
12. Multi-Language `LocalizationService` (EN / zh-CN)
13. Live `RuntimeSimulationFaultSource`, `OperationTracer`, `GMDebugOverlay` commands, and `HCGF Studio -> Simulation & Diagnostics` live bridge

## How to Run in Unity
1. Open menu **HCGF -> Samples -> Build Flagship Sample Scene** to generate `Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity`.
2. Press **Play** to interact with all 13 systems directly in the Game view, and open **HCGF -> Studio -> Open HCGF Studio -> Simulation & Diagnostics** to inject live faults and inspect live operation traces & dual-ledger trails.
3. Run **Unity PlayMode Tests** (`OrbitMergeFlagshipPlayTests`) or `./Tools/Scripts/run_unity_tests.sh play`.

## Pure .NET Headless Harness
- `Assets/Samples/OrbitMergeFlagship/Core/OrbitMergeFlagshipSession.cs` runs headless in `Tools/DotNet/Tests/HCGF.FitnessAndConsumers.Tests`.
