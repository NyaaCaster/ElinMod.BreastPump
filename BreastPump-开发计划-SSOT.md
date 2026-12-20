# BreastPump 开发计划（SSOT）

本文是 BreastPump 的唯一实施依据。初始方案见 [BreastPump 设计方案.md](./BreastPump%20设计方案.md)，其中与本文不一致的内容以本文为准。修改设计时先更新本文，再按本文实施。

## 项目与目标版本

- GitHub 仓库：[NyaaCaster/ElinMod.BreastPump](https://github.com/NyaaCaster/ElinMod.BreastPump)
- Mod 标题：`BreastPump`
- Mod ID：`nyaacaster.breastpump`
- 作者：`NyaaCaster`
- 目标游戏版本：Elin `0.23.362.1`（EA 23.362 Patch 1）
- 包兼容版本：`0.23.362.1`。这是游戏兼容版本，不是 Mod 发布版本。
- Mod 类型：新增物品、配方和 Script Trait 的内容 Mod。
- 主要实现目录：`package/`。物品图像使用 `package/Texture/`，C# 脚本使用 `package/Script/`，数据表和本地化文件按游戏随附的 Modding Kit 格式放在 `package/LangMod/`。

## 物品定义

| 字段 | 定义 |
| --- | --- |
| Thing ID | `nyaa_thing_breastpump` |
| 中文名 | 榨乳机 |
| 英文名 | Breast Pump |
| 日文名 | 搾乳機 |
| 中文描述 | 自动挤奶并收集的工具设备。 |
| 英文描述 | Automatically milks a restrained creature and collects the milk. |
| 日文描述 | 拘束した生き物から自動で乳を搾り、収集する器具。 |
| 类别 | `processor`，沿用蜂箱 `beehive` |
| 图像引用 | Thing 源表使用独立资源 `@obj` |
| 阴影索引 | `idShadow = 0` |
| 容器尺寸 | 2×2，共 4 格 |
| 容器样式 | `crate` |

图像源文件原位于项目根目录 `BreastPump.png`，实际开发开始时已移动并重命名为 `package/Texture/nyaa_thing_breastpump.png`，PNG 为 64×64 RGBA。此图像是榨乳机独立资源，不生成同名 `.pref`。源表引用 `@obj`，不要将文件放入 `.ref` 或游戏安装目录。

源表的基础数值沿用蜂箱 `beehive` 行的 sort `100`、value `6000`、LV `30`、HP `100`、weight `15000` 和 range `1`，默认材料使用 `iron`。配方制作设备设为 `workbench`。这些值是原设计未指定字段的实现基准。

容器由自定义 Trait 初始化为 2×2，并使用 `crate` 库存样式。不要把 `milk` 写成 `TraitBaseContainer` 的容器内容参数，因为该参数会参与预置物品生成逻辑，而不是限定容器可存物品。榨乳机新建时容器应为空。

## 拘束与交互

榨乳机只允许拘束符合原版 `ActRestrain` 条件的目标。目标必须存活、当前未被拘束、不是多格角色、没有宿主，且目标与玩家均处于玩家阵营区域。原版对敌对目标的抵抗行为继续生效。

由榨乳机 Trait 复用 `TraitShackle` 的拘束能力。设备用 `owner.c_uidRefCard` 记录目标 UID，目标用 `isRestrained` 表示拘束状态，拘束后使用原版的移动限制和抖动表现。自定义 Trait 在 Script 入口注册，注册流程参考 BrothelBusiness 的 `TypeQualifier.Declared`、`ClassCache.modTypes` 和缓存清理实现。

一台榨乳机同时只允许引用一个被拘束单位。已有有效拘束目标时，原版 `ActRestrain.CanPerform` 对该设备返回失败，防止覆盖 UID 后留下无法解除的拘束。

榨乳机同时需要实现 2×2 容器行为。枷锁 Trait 与容器 Trait 不能通过 C# 多重继承组合，因此自定义 Trait 以枷锁为基类，并实现容器的 `IsContainer`、`IDInvStyle`、`owner.things.SetSize(2, 2)` 容量初始化和库存界面打开行为。容器打开沿用 `LayerInventory.CreateContainer(owner.Thing)`。容器对外提供普通物品库存，不允许将被拘束单位作为容器库存物品移入或移出。

交互规则如下：

- 对设备执行原版拘束操作时，把合法目标拘束在设备所在格。
- 拘束期间继续使用原版拘束动画和位置规则。
- 设备的左键主要操作打开榨乳机容器。
- 设备与被拘束单位的中键菜单不显示“训练”，也不允许作为训练目标。
- 被拘束单位的交互菜单提供“解除拘束”。解除后清除设备 UID 引用和目标拘束状态，并恢复原版 AI 选取流程。
- 设备拆除、破坏或卸下时自动解除其目标拘束。设备生命周期补丁必须覆盖正常卸下和销毁路径，并保证异常或重复触发时不会留下失效 UID。
- 保存和载入后根据设备 UID 引用恢复设备与目标的对应关系；失效引用应清理，不得继续锁定单位。

BrothelBusiness 的 `BrothelRestraints`、`BrothelRestraintRefreshPatch`、`BrothelGoalPatch` 和拘束 UI 实现作为本地参考。只复用符合榨乳机规则的通用做法，不引入妓院经营、年龄限制或工作板条件。

## 产奶结算

### 结算时间

每个已安装且仍拘束有效目标的榨乳机，在游戏内每天 `00:00`、`06:00`、`12:00`、`18:00` 各进行一次独立判定。判定挂接逐小时模拟入口 `FactionBranch.OnSimulateHour(VirtualDate date)`，并以 `date.hour` 匹配四个结算时点。结算应覆盖游戏正常推进和区域模拟，不得对同一设备、同一时点重复处理。

设备必须安装在玩家阵营家园区域，目标必须存活、仍被该设备引用并处于拘束状态。居民与家畜一视同仁。榨乳机不要求牧场设施，也不读取或消耗牧场库存。

### 产出概率

结算时读取当前家园 `FactionBranch` 的繁殖期政策等级 `branch.Evalue(2827)`，以及目标生物种族的 `race.breeder`。公式沿用原版家畜每日产出判定：

```text
policyLevel = 当前家园分支的繁殖期政策等级（branch.Evalue(2827)）
N = 2500 - floor(sqrt(policyLevel × 100))
成功条件 = target.race.breeder >= EClass.rnd(N)
```

应保留游戏原生 `EClass.rnd(N)` 的随机范围和比较符号，不改写成不同的百分比公式。繁殖期政策数据 ID 为 `2827`，别名 `breed_season`。不增加额外的技能、好感度、单位等级、性别或体型修正。目标种族 `breeder` 字段为 0 时仍执行同一公式。

此项只判定是否产出。榨乳机不进行蛋与奶的二选一，判定成功时只生成奶。

### 奶的生成与存放

每次成功判定生成 1 份奶，使用 `target.MakeMilk(effect: false, num: 1, addToZone: false)` 创建奶，使奶沿用原版单位来源和附魔处理，并由榨乳机代码决定存放位置。每个结算时点最多生成 1 份奶。

以结算日期的 `GetRaw()` 值存储在榨乳机的 `BreastPump.LastSettlement` 字段，作为设备级重复事件保护。生成后先用 `ThingContainer.IsFull` 检查 2×2 容器并尝试加入。加入成功则留在容器中。若容器无法接收该物品或已满，奶掉落在榨乳机当前所在的地面格。容器满载不跳过概率判定，也不取消当次成功产出。

家畜原有繁殖结算保持不变。榨乳机拘束不阻止每日 `05:00` 原版 `FactionBranch.DailyOutcome` 中家畜自身的蛋/奶产出，也不更改其牧场要求和库存消耗。榨乳机额外的四次判定与原版家畜结算互不替代。

## 制作配方与商店

配方产物为榨乳机 `nyaa_thing_breastpump`。材料与数量如下：

| 材料 | 游戏 Thing ID | 数量 |
| --- | --- | ---: |
| 原木 | `log` | 3 |
| 结实的绳子 | `rope` | 2 |
| 钉子 | `nail` | 1 |
| 锭 | `ingot` | 3 |
| 空瓶 | `potion_empty` | 2 |

空瓶 Thing ID 参考 `mods/BrothelBusiness/package/LangMod/EN/Source.xlsx` 的 Thing `990006`（避孕药）材料字段 `potion_empty,#milk`。BreastPump 配方沿用其中的空瓶 ID，数量按本方案设为 2。

配方在驯兽师 `merchant_pet` 商店出售，基础价格为 100 奥伦，并沿用驯兽师原版商店的刷新和补货周期。商品是榨乳机配方书，购买后按原版配方学习流程登记配方。

配方书在原版 `Trait.OnBarter` 完成本轮驯兽师库存补货后加入现有 `chest_merchant`。价格在当前与 `merchant_pet` 的交易中固定为每本 100 奥伦，出售回收价格保留原版计算。

BrothelBusiness 的 `BrothelMerchant` 可参考配方书生成、商店库存插入、配方发现拦截和价格设置方式。BreastPump 必须把商品注入目标 `merchant_pet`，不得创建新商人或更改其他商店库存。

## 参数汇总

| 参数 | 固定值 |
| --- | --- |
| Thing ID | `nyaa_thing_breastpump` |
| 自定义 Trait | `TraitBreastPump` |
| 容器宽×高 | `2×2` |
| 容器样式 | `crate` |
| 产奶结算小时 | `0, 6, 12, 18` |
| 每次成功产量 | `1` 份奶 |
| 繁殖期政策元素 ID | `2827` |
| 概率上限参数 | `2500` |
| 概率取整 | `floor(sqrt(policyLevel × 100))` |
| 配方基础售价 | `100` 奥伦 |
| 配方商人 | `merchant_pet` |
| 阴影索引 | `idShadow = 0` |
| 图像资源目标路径 | `package/Texture/nyaa_thing_breastpump.png` |

## 实施顺序

1. [x] 建立 `package/package.xml`，写入标题、ID、作者和兼容版本 `0.23.362.1`。
2. [x] 将图像移动并重命名为 `package/Texture/nyaa_thing_breastpump.png`，确认 RGBA 透明通道。
3. [x] 新增 Thing 源表行和中文、英文、日文名称及描述，设置 `BreastPump`、`@obj`、4 格容量、`crate` 库存样式和默认阴影索引 0。
4. [x] 实现并注册自定义 Trait，完成容器打开、拘束、解除、训练禁用和设备移除时自动解除。
5. [x] 实现每日四个时点的独立产奶判定、容器接收、满载掉落、UID 恢复和重复事件保护。
6. [x] 新增制作配方，将配方书注入 `merchant_pet` 的原版补货流程，并设置基础售价 100 奥伦。
7. [ ] 在游戏中检查源表加载、配方、商店刷新、容器界面、拘束/解除、时间结算和卸下设备行为。

## 开发验证记录

- 2026-12-18：使用本机 Elin EA 23.362 Patch 1 的 Runtime MCP Roslyn，将 `package/Script/` 下三份脚本作为同一程序集编译，并成功执行 `EScriptLoad()` 与 `EScriptUnload()`。入口完成 Trait 注册和 Harmony 补丁安装，卸载后清理注册与补丁。该验证覆盖脚本编译及入口生命周期，不代表游戏内交互流程已验收。
- 2026-12-18：`package/package.xml` 可解析，`SourceLocalization.json` 可解析，`Source.xlsx` 的 `Thing` 工作表含有 Thing `990008` 数据行，资源文件位于 `package/Texture/990008.png`。
- 2026-12-18：首次游戏内测试发现 Thing 行误放在源表第 3 行，游戏将其作为默认值行读取，导致 `990008` 未加入 Thing 数据并使配方书显示随机物品名称。已按 BrothelBusiness 的游戏源表模板插入第 3 行默认数据，将榨乳机行移至第 4 行，并确认布局和数据 ID。
- 2026-12-18：按用户要求将 `package/` 内文件部署到 `G:\SteamLibrary\steamapps\common\Elin\Package\Mod_BreastPump`。更新后的 `Source.xlsx` 已重新部署且开发包与部署副本 SHA-256 相同。游戏需重启后重新载入源表，随后验证物品名和商店配方书显示。
- 2026-12-18：按 BrothelBusiness 发布材料标准新增 `.docs/workshop/schinese.txt`、`english.txt`、`japanese.txt` 三语 Workshop 说明，并新增 `package/preview.jpg`。预览图为 1024×1024 RGB JPEG，沿用图标、金色边框、中心装饰和底部双行标题布局，底部改用农场色田地与木栅栏装饰，标题文字为 `BreastPump` 与 `搾乳機`。
- 2026-12-18：已发布 Steam Workshop，PublishedFileId `3857991985`，App ID `2135150`，公开状态为 Public，metadata 为 `nyaacaster.breastpump`，标签为 `Item`。已通过英文、日文（`japanese`）和简体中文（`schinese`）三语更新，并添加内容描述符 `k_EUGCContentDescriptor_GratuitousSexualContent`。

## 验收标准

- 游戏版本 `0.23.362.1` 能识别并加载 Mod，Thing `nyaa_thing_breastpump` 可生成，图像显示正确且使用 `idShadow=0`。
- 容器显示 2×2 四格，能打开、取放奶，不能误收拘束单位。
- 符合原版 `ActRestrain` 条件的居民或家畜可以拘束。目标不能移动，显示拘束动画，且不出现训练选项。
- 中键菜单可解除拘束。解除后单位恢复 AI。正常卸下、破坏设备均自动解除拘束。
- 每日四个指定时点各只结算一次，成功率使用文档公式。单次成功产出 1 份奶。
- 容器有空位时奶存入设备。容器满载时概率仍照常判定，成功产物掉落在设备格。
- 榨乳机不依赖牧场、不消耗牧场库存。家畜在榨乳机上的额外判定与每日 05:00 原版繁殖结算同时保留。
- 驯兽师商店出现配方书，基础售价为 100 奥伦，并随原版补货周期刷新。

## 尚待验证的实现边界

- 当前设计未说明世界区域以外、家园未处于活动/模拟状态时是否追补错过的结算。实现默认只在游戏逐小时模拟入口实际触发时判定，不累积离线漏过的时点。
- 当前设计的概率公式直接照搬原版家畜逻辑，其中 `EClass.rnd(N)` 的实际随机整数范围及 `race.breeder` 数据范围需在目标版本运行测试中确认；不得在确认前将其换算成 UI 百分比。

以下核心参数已确认，不属于待决项：制作材料空瓶为 `potion_empty`，数量 2；每次成功产奶判定产出 1 份奶。

