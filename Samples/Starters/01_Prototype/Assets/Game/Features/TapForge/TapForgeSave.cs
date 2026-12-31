using HCGF.Contracts.Save;

namespace Game.Features.TapForge
{
    /// <summary>
    /// Declarative v2 save model. HCGF.Codegen generates zero-GC SaveBinaryIO serialization
    /// and automatic DI registration at compile time.
    /// </summary>
    [HcgfSave("starter.tapforge", Version = 1)]
    public sealed partial class TapForgeSave
    {
        [SaveField(0)] public int Stage { get; set; }
        [SaveField(1)] public long LastDailyClaimDay { get; set; }
    }
}
