using HCGF.Contracts.Save;

namespace Game.Features.TapForge
{
    // Unchanged from 01_Prototype! Upgrading to IAA requires ZERO save migration or rewrite.
    [HcgfSave("starter.tapforge", Version = 1)]
    public sealed partial class TapForgeSave
    {
        [SaveField(0)] public int Stage { get; set; }
        [SaveField(1)] public long LastDailyClaimDay { get; set; }
    }
}
