#if UNITY_5_3_OR_NEWER
using HCGF.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Features.TapForge
{
    public sealed class TapForgeView : ViewBase
    {
        [SerializeField] private TMP_Text _headerText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _clearStageButton;
        [SerializeField] private Button _dailyBonusButton;
        [SerializeField] private Button _upgradeButton;

        public Button ClearStageButton => _clearStageButton;
        public Button DailyBonusButton => _dailyBonusButton;
        public Button UpgradeButton => _upgradeButton;

        public void Render(int stage, long coins, long forgeLevel, bool canClaimDaily, string status)
        {
            if (_headerText != null) _headerText.text = $"Stage {stage} | Coins {coins} | Forge Lv.{forgeLevel}";
            if (_statusText != null) _statusText.text = status ?? string.Empty;
            if (_dailyBonusButton != null) _dailyBonusButton.interactable = canClaimDaily;
        }
    }
}
#else
using HCGF.Contracts.UI;

namespace Game.Features.TapForge
{
    public sealed class TapForgeView : IWindowView
    {
        public string LastStatus { get; private set; }
        public void Render(int stage, long coins, long forgeLevel, bool canClaimDaily, string status) => LastStatus = status;
        public void SetVisible(bool visible) { }
        public void DestroyView() { }
    }
}
#endif
