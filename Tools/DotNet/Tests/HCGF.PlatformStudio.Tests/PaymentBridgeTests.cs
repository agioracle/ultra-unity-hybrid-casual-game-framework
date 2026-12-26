using System.Threading;
using HCGF.Contracts.Monetization;
using HCGF.Adapter.Douyin;
using HCGF.Adapter.WeChat;
using TTSDK;
using WeChatWASM;

namespace HCGF.PlatformStudio.Tests
{
    internal static partial class Program
    {
        private static void WeChatPaymentBinding()
        {
            var config = new WeChatAdapterConfig { MidasOfferId = "test", MidasEnv = 1, SkuBuyQuantities = { ["pack"] = 60 } };
            var bridge = new WeChatSdkBridge(config);
            var preflight = (IStoreCheckoutPreflight)bridge.CreatePurchaseChannel();
            Assert(!preflight.CheckCheckout("99999").IsReady && preflight.CheckCheckout("pack").IsReady,
                "Preflight must use the explicit SKU mapping");
            int calls = 0;
            WX.Payment = option =>
            {
                calls++;
                Assert(option.env == 1 && option.buyQuantity == 60 && option.outTradeNo == "order", "WX checkout parameters");
                option.fail(new GeneralCallbackResult { errCode = -2 });
                option.success(new GeneralCallbackResult());
            };
            try
            {
                foreach (var sku in new[] { "", "99999", "missing" })
                    Assert(!bridge.ExecuteMidasPaymentAsync(sku, "order").GetAwaiter().GetResult().Succeeded && calls == 0,
                        "WX inferred price from SKU");
                Assert(!bridge.ExecuteMidasPaymentAsync("pack", " ").GetAwaiter().GetResult().Succeeded && calls == 0,
                    "WX missing order");
                Assert(bridge.ExecuteMidasPaymentAsync("pack", "order").GetAwaiter().GetResult().IsCancelled && calls == 1,
                    "WX late success overrode cancellation");
            }
            finally { WX.Payment = null; }
        }

        private static void DouyinPaymentBinding()
        {
            var config = new DouyinAdapterConfig { PayEnv = 1, SkuBuyQuantities = { ["pack"] = 120 } };
            var bridge = new DouyinSdkBridge(config);
            var preflight = (IStoreCheckoutPreflight)bridge.CreatePurchaseChannel();
            Assert(!preflight.CheckCheckout("99999").IsReady && preflight.CheckCheckout("pack").IsReady,
                "Preflight must use the explicit SKU mapping");
            int calls = 0;
            TT.Payment = (info, ok, fail) =>
            {
                calls++;
                Assert((int)info["env"] == 1 && (int)info["buyQuantity"] == 120 && (string)info["customId"] == "order",
                    "TT checkout parameters");
                ok();
                fail(-2, "late");
            };
            try
            {
                foreach (var sku in new[] { "missing", "99999", "" })
                    Assert(!bridge.ExecuteGamePaymentAsync(sku, "order").GetAwaiter().GetResult().Succeeded && calls == 0,
                        "TT inferred price from SKU");
                Assert(!bridge.ExecuteGamePaymentAsync("pack", null).GetAwaiter().GetResult().Succeeded && calls == 0,
                    "TT missing order");
                Assert(bridge.ExecuteGamePaymentAsync("pack", "order", new CancellationToken(true))
                    .GetAwaiter().GetResult().IsCancelled && calls == 0, "TT cancelled before checkout");
                var result = bridge.ExecuteGamePaymentAsync("pack", "order").GetAwaiter().GetResult();
                Assert(result.Succeeded && result.Value == "order" && calls == 1, "TT order not bound to first callback");
            }
            finally { TT.Payment = null; }
        }
    }
}
