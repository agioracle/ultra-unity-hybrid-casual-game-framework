# 配方：新增内购商品与补单闭环（`add-iap-product`）

[样本商品源](../../Samples/Verification/OrbitMergeFlagship/Sources/ConfigSource/JSON/tables/ProductConfig.json)包含服务端发奖字段。客户端[目录映射](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L90)只读取商品、渠道 SKU 和兜底价格信息。服务端独立决定发奖。用 [Order Lab](../../Samples/Verification/OrbitMergeFlagship/README.md#order-lab-验单与补单)验证重试、撤销和补单，真实渠道验签需另验。下文 `--project .` 针对宿主，操作样本时改用 `--project Samples/Verification/OrbitMergeFlagship`，开发模拟配置应被 Release Doctor 拦截。

- **前置必读**：[Docs/modules/monetization-sdk.md](../modules/monetization-sdk.md) · `Server/hcgf-bff/api/openapi.yaml`
- **黄金样板**：`Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs`（`FlagshipProductCatalogSource`）与 `OrbitMergeUseCase.cs`（`BuyNoAdsPackAsync`）

## 涉及文件清单

- 修改：`Sources/ConfigSource/<JSON|Luban>/` 中的 `ProductConfig` 表（添加逻辑 `ProductId` 与四端 SKU 映射）
- 重新生成：`Assets/Game/Core/Configs/Generated/ProductConfig.g.cs` 与 `Assets/Game/Configs/Tables/ProductConfig.json`
- 修改：`Assets/Game/Features/<Feature>/<Feature>UseCase.cs`（调用 `IPurchaseService.PurchaseAsync`）
- 修改（若需服务端验单发奖）：`Server/hcgf-bff/` 商品目录配置与单测

## 确定性步骤

1. **在单一配置源登记商品与四端 SKU**：
   - 在 `ProductConfig` 表新增条目，显式配置逻辑 `ProductId`、`Kind`（`Consumable` / `NonConsumable` / `Subscription`）、四渠道 SKU（`AppleSku` / `GooglePlaySku` / `WeChatSku` / `DouyinSku`）、兜底价格 `FallbackPriceUsd` 与币种 `CurrencyCode`。
   - 微信和抖音直付分别在 WeChatAdapterSettingsAsset、DouyinAdapterSettingsAsset 的 skuBuyQuantities 中填写渠道 storeSku 和正整数 buyQuantity，数量需与渠道和服务端商品一致。纯数字 SKU 也必须映射。不要从 SKU 猜价格。配置区服、环境及微信 Midas OfferId，测试环境显式设为 1。用组合根注册设置并检查 CheckCheckout，不要手工创建渠道。模拟广告及开发版 Order Lab 不提供真实支付凭据。
   - 导出配置并验证零漂移：
     ```bash
     dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- config export --project .
     dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- config check --project .
     ```
2. **通过 `IProductCatalogSource` 接入商品目录**：
   - 参考 `FlagshipProductCatalogSource`，将导出的 `ProductConfigTable` 映射为 `ProductDefinition`；在 `RuntimeSettingsRegistry` 开启 `ProductCatalogSettings { RequireRegisteredProducts = true }` 防止未登记商品误下单。
3. **在业务 UseCase 调用契约接口**：
   - 注入 `IPurchaseService`（及 `IEntitlementQuery` / `IEconomyQueryPort`），通过 `await _purchases.PurchaseAsync("<product_id>", ct)` 发起购买（服务层进入交易后会自动切换至 `MonetizationTransactionGuard.TransactionToken`，关闭 UI 窗口不会中断结算）。
   - **严禁在客户端直接发放付费权益或跳过服务端验单**；发货与权益授予统一由 `PurchaseOrderProcessor` 在服务端验单通过后经 `EntitlementService` + `MonetizationFulfillmentService` 完成。
4. **区分双协议族与补单路径**：
   - **Family A（Apple / Google）**：客户端提交 `receiptToken` 至 `POST /v1/iap/verify-receipt`，验证落盘 `Verified + Fulfilled` 后执行 Confirm-Only `AcknowledgeOrConsumeAsync`。
   - **Family B（微信米大师 / 抖音）**：客户端调用 `POST /v1/iap/precreate` 创建待付订单，等待平台 S2S 推送 `POST /v1/iap/webhook/push`，轮询 `GET /v1/iap/orders/{orderId}`。
5. **确认 BFF 侧商品定义与退款扣回测试**：
   - 若使用 `Server/hcgf-bff`，同步补齐商品发放配置，并验证 `/v1/iap/verify-receipt`、`/v1/iap/precreate` + `/v1/iap/webhook/push`、以及 `/v1/iap/refund` 幂等扣回 `Paid` 余额。

## 机器自检闭环（必须全绿）

```bash
./Tools/Scripts/verify_all.sh
(cd Server/hcgf-bff && go test -race -v ./...)
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- doctor --release --project .
```

## 人类验收交接（Human-in-the-Loop）

- 在 Apple App Store Connect / Google Play Console / 微信米大师 / 抖音小游戏后台配置完全一致的 SKU 与回调地址（Webhook Secret Fail-Closed 配置）。
- 真机沙盒实测：正常购买、支付后杀进程重进补单（Confirm-Only 不重复发货）、切号不串单、以及退款后权益回收。
