#if UNITY_5_3_OR_NEWER && HCGF_HAS_WECHAT_SDK
using System;
using System.Collections.Generic;
using HCGF.Runtime.Settings;
using UnityEngine;

namespace HCGF.Adapter.WeChat
{
    [Serializable]
    public struct WeChatAdPlacementEntry
    {
        public string placement;
        public string adUnitId;
    }

    [Serializable]
    public struct WeChatSkuQuantityEntry
    {
        public string storeSku;
        public int buyQuantity;
    }

    [CreateAssetMenu(menuName = "HCGF/Settings/WeChat Adapter Settings", fileName = "WeChatAdapterSettings")]
    public sealed class WeChatAdapterSettingsAsset : HcgfModuleSettingsAsset
    {
        [Header("Ad Unit IDs")]
        public string rewardedAdUnitId = string.Empty;
        public string interstitialAdUnitId = string.Empty;
        public string bannerAdUnitId = string.Empty;
        [Min(30)] public int bannerRefreshIntervalsSec = 30;
        public WeChatAdPlacementEntry[] placementAdUnitOverrides = Array.Empty<WeChatAdPlacementEntry>();

        [Header("Midas Virtual Payment")]
        public string midasOfferId = string.Empty;
        public string midasZoneId = "1";
        [Tooltip("0 = production, 1 = sandbox")]
        [Range(0, 1)] public int midasEnv = 0;
        public bool forceIosCustomerServiceRedirect;
        public string customerServiceTitle = "Contact Customer Service";
        public WeChatSkuQuantityEntry[] skuBuyQuantities = Array.Empty<WeChatSkuQuantityEntry>();

        public override Type SettingsType => typeof(WeChatAdapterConfig);

        public override object BuildSettings()
        {
            var cfg = new WeChatAdapterConfig
            {
                RewardedAdUnitId = rewardedAdUnitId ?? string.Empty,
                InterstitialAdUnitId = interstitialAdUnitId ?? string.Empty,
                BannerAdUnitId = bannerAdUnitId ?? string.Empty,
                BannerRefreshIntervalsSec = Math.Max(30, bannerRefreshIntervalsSec),
                MidasOfferId = midasOfferId ?? string.Empty,
                MidasZoneId = string.IsNullOrWhiteSpace(midasZoneId) ? "1" : midasZoneId.Trim(),
                MidasEnv = midasEnv,
                ForceIosCustomerServiceRedirect = forceIosCustomerServiceRedirect,
                CustomerServiceTitle = string.IsNullOrWhiteSpace(customerServiceTitle) ? "Contact Customer Service" : customerServiceTitle,
                PlacementAdUnitOverrides = new Dictionary<string, string>(StringComparer.Ordinal),
                SkuBuyQuantities = new Dictionary<string, int>(StringComparer.Ordinal)
            };

            if (placementAdUnitOverrides != null)
            {
                for (var i = 0; i < placementAdUnitOverrides.Length; i++)
                {
                    var e = placementAdUnitOverrides[i];
                    if (!string.IsNullOrWhiteSpace(e.placement) && !string.IsNullOrWhiteSpace(e.adUnitId))
                        cfg.PlacementAdUnitOverrides[e.placement.Trim()] = e.adUnitId.Trim();
                }
            }

            if (skuBuyQuantities != null)
            {
                for (var i = 0; i < skuBuyQuantities.Length; i++)
                {
                    var e = skuBuyQuantities[i];
                    if (!string.IsNullOrWhiteSpace(e.storeSku) && e.buyQuantity > 0)
                        cfg.SkuBuyQuantities[e.storeSku.Trim()] = e.buyQuantity;
                }
            }

            return cfg;
        }
    }
}
#endif
