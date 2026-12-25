#if UNITY_5_3_OR_NEWER && HCGF_HAS_DOUYIN_SDK
using System;
using System.Collections.Generic;
using HCGF.Runtime.Settings;
using UnityEngine;

namespace HCGF.Adapter.Douyin
{
    [Serializable]
    public struct DouyinAdPlacementEntry
    {
        public string placement;
        public string adUnitId;
    }

    [Serializable]
    public struct DouyinSkuQuantityEntry
    {
        public string storeSku;
        public int buyQuantity;
    }

    [CreateAssetMenu(menuName = "HCGF/Settings/Douyin Adapter Settings", fileName = "DouyinAdapterSettings")]
    public sealed class DouyinAdapterSettingsAsset : HcgfModuleSettingsAsset
    {
        [Header("Ad Unit IDs")]
        public string rewardedAdUnitId = string.Empty;
        public string interstitialAdUnitId = string.Empty;
        public string bannerAdUnitId = string.Empty;
        [Min(30)] public int bannerRefreshIntervalsSec = 30;
        public DouyinAdPlacementEntry[] placementAdUnitOverrides = Array.Empty<DouyinAdPlacementEntry>();

        [Header("Douyin Game Payment")]
        public string zoneId = "1";
        [Tooltip("0 = production, 1 = sandbox")]
        [Range(0, 1)] public int payEnv = 0;
        public string currencyType = "CNY";
        public DouyinSkuQuantityEntry[] skuBuyQuantities = Array.Empty<DouyinSkuQuantityEntry>();

        public override Type SettingsType => typeof(DouyinAdapterConfig);

        public override object BuildSettings()
        {
            var cfg = new DouyinAdapterConfig
            {
                RewardedAdUnitId = rewardedAdUnitId ?? string.Empty,
                InterstitialAdUnitId = interstitialAdUnitId ?? string.Empty,
                BannerAdUnitId = bannerAdUnitId ?? string.Empty,
                BannerRefreshIntervalsSec = Math.Max(30, bannerRefreshIntervalsSec),
                ZoneId = string.IsNullOrWhiteSpace(zoneId) ? "1" : zoneId.Trim(),
                PayEnv = payEnv,
                CurrencyType = string.IsNullOrWhiteSpace(currencyType) ? "CNY" : currencyType.Trim(),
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
