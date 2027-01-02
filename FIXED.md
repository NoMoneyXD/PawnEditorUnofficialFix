# 修复索引

本文是 [README](README.md) 的技术附件，记录每个已经修复的问题对应哪个版本、位于哪个文件、由哪个补丁方法实现，以及 Harmony 实际修改了哪个目标。

所有补丁都在 [`PawnEditorUnofficialFix.UnofficialFixPatches`](Source/UnofficialFixBootstrap.cs) 这个 partial class 中。启动入口是 [`UnofficialFixBootstrap`](Source/UnofficialFixBootstrap.cs) 的 `[StaticConstructorOnStartup]` 静态构造函数，它调用 `UnofficialFixPatches.Install()`。表中的“安装入口”都是这个类里的方法；“目标”指 Harmony 实际附加补丁的原版方法或 Pawn Editor 方法。

## 快速索引

| ID | 问题 | 首次处理版本 | 当前安装入口 |
| --- | --- | --- | --- |
| SL-01 | Pawn 引用保存后变成裸 LoadID | 1.0.0 | `Install()` |
| SL-02 | 加载时文化或文化确定性回退错误 | 1.1.0 | `Install()` |
| SL-03 | 偏好颜色丢失并修改共享 ColorDef | 1.3.0 | `InstallFavoriteColorPatch` |
| TH-01 | Thought 行的删除按钮删错组 | 1.2.0 | `InstallThoughtPatches` |
| TB-01 | 重新打开编辑器后表格仍显示旧行 | 1.6.0 | `InstallTableCachePatches` |
| TB-02 | 就地修改后表格不刷新 | 1.8.0 | `InstallUITableAutoRefreshPatch` |
| TB-03 | 加载 Pawn 或 Colony 后编辑器状态过期 | 1.2.0 | `InstallTableCachePatches` |
| TB-04 | Colony/Caravan/World 列表错位 | 1.8.0 | `InstallPawnListIntegrityPatch` |
| DL-01 | 删除 Items 标签页的物品后行又出现并报查找错误 | 1.6.0 | `InstallEquipmentLootDeletePatch` |
| DL-02 | Gear/Loot 删除时重复调用 Discard | 1.6.0 | `InstallDiscardGuardPatches` |
| DL-03 | Pawn 删除无效、列表不更新或留下空尸体 | 1.6.0 | `InstallPawnDeletionPreparationPatches` |
| DL-04 | 删除确认回调异常、删错行或窗口不关闭 | 1.8.0 | 无独立补丁，移除旧的后缀 |
| DL-05 | 删除 Pawn 时清理单边关系抛出空引用 | 1.6.0 | `InstallRelationsCleanupPatch` |
| UI-01 | 动物/机械体年龄显示上一个 Pawn 的值 | 1.4.0 | `InstallAnimalMechAgeBufferPatch` |
| UI-02 | 动物/机械体年龄可以设为负数 | 1.4.0 | `InstallAnimalMechAgeLimitPatch` |
| UI-03 | No Faction 下仍能选择 Animals/Mechs 标签组 | 1.5.0 | `InstallNoFactionCategoryFix` |
| UI-04 | 编辑器已打开时 DevButton 关闭后又立即重开 | 1.6.1 | `InstallDevButtonTogglePatch` |
| UI-05 | 无派系机械体导致 No Faction 每帧空引用 | 1.9.0 | `InstallNoFactionHumanListFix` |
| UI-06 | 生命值页没有状态图标时刷空贴图警告 | 1.9.0 | `InstallHealthIconPatch` |
| UI-07 | 删除 Trait 时元素栈绘制抛出越界异常并中断窗口 | 1.9.1 | `InstallElementStackReentrancyPatch` |
| UI-08 | 删除 Trait 在左侧面板绘制回调内立即修改特质与积分 | 1.9.1 | `InstallTraitDeletionDeferralPatch` |
| ID-01 | 无派系角色持有者改派系时抛出空引用 | 1.5.0 | `InstallPreceptRoleNullOldFactionFix` |
| ID-02 | 可以分配原版规则拒绝的 Ideology 职位 | 1.5.1 | `InstallRoleAssignmentGuardPatch` |
| CP-01 | Copy/Paste 丢失物品、自我粘贴清空装备或列表不刷新 | 1.6.0 | `InstallCopyPastePatch` |

## 保存与加载

### SL-01 Pawn 引用保存与加载

- **首次处理版本：** 1.0.0。
- **当前源码：** [`Source/UnofficialFixBootstrap.cs`](Source/UnofficialFixBootstrap.cs)。
- **安装入口与补丁方法：** `Install()` 安装 `LookPrefix<T>`（prefix）。
- **目标：** `Scribe_References.Look<T>(ref T, string, bool)` 的开放泛型方法。
- **当前实现：** Pawn Editor 1.7 原本只钩住 `Look<ILoadReferenceable>()`，RimWorld 实际调用的却是 `Look<Faction>()`、`Look<Pawn>()`、`Look<Ideo>()` 等关闭实例化。本补丁为所有 `T : ILoadReferenceable` 接入 Pawn Editor 的 `SaveLoadUtility.InterceptReferences`。精确的 `Look<ILoadReferenceable>()` 仍交还原有前缀，避免两个补丁同时写同一个 XML 节点。
- **影响范围：** 所有通过 `Scribe_References.Look<T>` 保存或加载的 `ILoadReferenceable` 引用，不只是 Pawn Editor 自己调用的那些。

### SL-02 加载时的文化确定性

- **首次处理版本：** 1.1.0。
- **当前源码：** [`Source/UnofficialFixBootstrap.cs`](Source/UnofficialFixBootstrap.cs)。
- **安装入口与补丁方法：** `Install()` 安装 `LoadReferenceDataPrefix`（prefix）。
- **目标：** `PawnEditor.SaveLoadUtility.LoadReferenceData(string)`。
- **当前实现：** 加载嵌套的 `Pawn_IdeoTracker` 时，Pawn Editor 的 `currentPawn` 还没有由顶层 Pawn 设置。补丁只在 Pawn Editor 正在工作时介入：`__CURRENTPAWN` 回退到当前 `currentPawn` 或 `currentItem` 中的 Pawn，`__FACTIONIDEO` 回退到该 Pawn 的 `Faction.ideos.PrimaryIdeo`。这样读取文化引用时不会因为找不到 Pawn 而由原版随机分配文化并重置确定性。

### SL-03 偏好颜色持久化

- **首次处理版本：** 1.3.0；1.7.0 起支持任意 RGBA 自定义颜色。
- **当前源码：** [`Source/FavoriteColorPatch.cs`](Source/FavoriteColorPatch.cs)。
- **安装入口与补丁方法：** `InstallFavoriteColorPatch` 安装两个 prefix：`FavoriteColorCallbackPrefix` 和 `FavoriteColorDefLookPrefix`。
- **目标：**
  - Pawn Editor `TabWorker_Bio_Humanlike` 中保存当前 Pawn 的编译器闭包上的颜色回调，签名为 `void(Color)`；查找时优先选择 `<DoLeft>b__10`，否则按签名匹配。
  - `Scribe_Defs.Look<ColorDef>(ref ColorDef, string)` 的关闭实例化。
- **当前实现：** 偏好颜色回调原本直接改共享 `ColorDef.color`，而游戏只保存 Pawn 引用的 def。补丁改为给 `pawn.story.favoriteColor` 赋匹配的已加载 `ColorDef`；没有匹配项时创建一个不进入 `DefDatabase` 的私有 `ColorDef`，用 RGBA 文本作为 `defName`。保存时走正常 `Scribe_Defs.Look`，读取时由第二个 prefix 重建这个运行时 def。旧 1.7.0 的 `PawnEditorUnofficialFix_FavoriteColor_RGBA_` 十六进制名字仍可读取，并会在下次保存时改成当前 RGBA 格式。
- **影响范围：** 颜色选择回调和 `ColorDef` 的 def 读取；不改其他类型的 def。

## 思想与表格

### TH-01 Thought 行删除按钮

- **首次处理版本：** 1.2.0。
- **当前源码：** [`Source/ThoughtFixPatches.cs`](Source/ThoughtFixPatches.cs)。
- **安装入口与补丁方法：** `InstallThoughtPatches` 安装 `RepairThoughtRows`（postfix）。
- **目标：** `PawnEditor.TabWorker_Needs.GetRows(Pawn)`。
- **当前实现：** 原版每行的删除按钮读取共享静态 `NeedsCardUtility.thoughtGroup`，实际只能删掉最后一组，加载后还可能删到旧对象。补丁按原来相同的顺序和可见性规则重算每个显示组的 `Thought_Memory` 列表，捕获到对应行的删除委托中，并替换表格第 5 列的删除项。删除时直接从 `memories.Memories` 移除对象，避免 `RemoveMemory` 对已过期对象报 “but it's not here”，随后清理 Needs 表格缓存。
- **保护检查：** 重算的行数必须和表格行数一致；找不到删除列构造器或 `TexButton.Delete` 时记录警告并保持原行不变。

### TB-01 重新打开编辑器时的表格

- **首次处理版本：** 1.6.0。
- **当前源码：** [`Source/TableCachePatches.cs`](Source/TableCachePatches.cs)。
- **安装入口与补丁方法：** `InstallTableCachePatches` 安装 `PawnTabsOpenedPostfix` 和 `FactionTabsOpenedPostfix`（均为 postfix）。
- **目标：** `TabWorker<Pawn>.Notify_OpenedDialog()` 和 `TabWorker<Faction>.Notify_OpenedDialog()`。
- **当前实现：** 两个后缀分别遍历 Pawn 和 Faction 的已注册 tab worker，通过 `ClearOwnedTableCaches<T>` 找到每个 worker 自己直接持有的 `UITable<T>` 字段并调用 `ClearCache()`。已覆盖 Gear、Equipment/Loot、Animal/Mech 和 Settlements 等没有继承 `TabWorker_Table<T>` 的页面；没有遍历任意容器内部的表格。
- **维护备注：** TB-02 的自动刷新已经能在显示时使这些缓存的表格行失效。本项保留为打开编辑器时的显式清缓存；它不负责重建 `ColonyInventory`、Pawn 列表等非表格状态。

### TB-02 就地修改后的表格

- **首次处理版本：** 1.8.0；1.8.1 改为当前实现。
- **当前源码：** [`Source/TableCachePatches.cs`](Source/TableCachePatches.cs)。
- **安装入口与补丁方法：** `InstallUITableAutoRefreshPatch` 安装 `UITableOnGuiPrefix`（prefix）。
- **目标：** 每个实际使用的关闭泛型 `PawnEditor.UITable<T>.OnGUI(Rect, T)`。
- **当前实现：** Pawn Editor 只在 `target.GetHashCode()` 变化时重建行。补丁从 Pawn Editor 程序集和引用了它的已加载程序集中收集所有 `UITable<T>` 的 `T`，再逐个给 `UITable<T>` 安装前缀；每次 `OnGUI` 前用该关闭类型自己的 `target` 字段把缓存目标清成 `null`（值类型用默认值），让原方法重新取行。这样 Gear 的 Repair all 等就地修改会反映到表格，不必在每个编辑动作后手动 `ClearCache()`。
- **1.8.0 到 1.8.1：** 1.8.0 用开放泛型的 `FieldInfo` 读写私有字段，在该运行时抛出 “Late bound operations cannot be performed ...” 并被日志吞掉；它还只在 `EventType.Repaint` 清理，Gear 页仍然不刷新。1.8.1 改用关闭类型的字段，并且不再限制事件类型。
- **维护备注：** “每次 GUI pass”可能包括 Layout、Repaint 和输入事件，因此会在一次画面更新中被调用多次，代价是每次重算并排序行。这是为正确性做的取舍，大列表上的性能需要单独观察。

### TB-03 加载 Pawn Editor 文件后的状态刷新

- **首次处理版本：** 1.2.0。当前刷新位置和重建范围始于 1.6.0；1.8.0、1.8.1 又补上了统一的表格显示刷新。
- **当前源码：** [`Source/TableCachePatches.cs`](Source/TableCachePatches.cs)。
- **安装入口与补丁方法：** `InstallTableCachePatches` 安装 `FileInteractionPostfix`（postfix）。
- **目标：** `PawnEditor.Dialog_PawnEditorFiles.DoFileInteraction(string)`。
- **当前实现：** 后缀只在实例是 `Dialog_PawnEditorFiles_Load` 时调用 `RefreshAfterLoad()`。此时整个文件加载 lambda（包括结束后才执行的 `Map.FinalizeLoading`）已经结束。刷新依次执行：
  1. 通过 `ClearAnimalMechAgeBuffers()` 清空动物/机械体年龄输入缓冲（UI-01 提供）。
  2. 游戏内时调用 `ColonyInventory.RecacheItems()`，重建地图物品快照。
  3. 调用 `PawnEditor.PawnEditor.DoRecache()` 重建左侧 Pawn 列表、派系概览和选中 Pawn，同时保留 No Faction 模式（UI-03 会介入）。
  4. 调用 `TabWorker<Pawn>.Notify_OpenedDialog()` 和 `TabWorker<Faction>.Notify_OpenedDialog()`，显式清理表格缓存。
- **历史：** 1.2.0 在 `ScribeLoader.FinalizeLoading` 清缓存，早于地图真正生成加载的 Thing 和 Pawn；1.6.0 移到完整加载结束后并增加物品快照、Pawn 列表和派系概览重建。表格自动刷新（TB-02）不能替代这里的状态重建。

### TB-04 Colony、Caravan、World 列表对齐

- **首次处理版本：** 1.8.0。
- **当前源码：** [`Source/PawnListIntegrityPatch.cs`](Source/PawnListIntegrityPatch.cs)。
- **安装入口与补丁方法：** `InstallPawnListIntegrityPatch` 安装 `PawnListerAddPawnPrefix`（prefix）。
- **目标：** `PawnEditor.PawnLister.AddPawn(object, Pawn)`。
- **当前实现：** 商队成员也会被 `UpdateCache` 按 `WorldPawns` 再收集一次。原 `AddPawn` 先向平行的 `locations`、`sections` 追加，再由基类跳过重复的 `pawns`，导致三个列表从该处开始错位，标题、删除、排序和传送会对应到错误位置。前缀先检查 `PawnListerBase.pawns`，已存在时不调用原方法，三个列表保持一一对应。

## 删除与清理

### DL-01 Items 标签页删除物品

- **首次处理版本：** 1.6.0。
- **当前源码：** [`Source/EquipmentLootDeletePatch.cs`](Source/EquipmentLootDeletePatch.cs)。
- **安装入口与补丁方法：** `InstallEquipmentLootDeletePatch` 安装 `EquipmentLootDeletePrefix`（prefix）。
- **目标：** `TabWorker_EquipmentLoot.GetRows` 内的无参数删除闭包；`FindEquipmentLootDeleteAction` 在嵌套类型中找持有 `Thing` 字段且方法名以 `<GetRows>` 开头的闭包。
- **当前实现：** 前缀替代整个原删除委托：忽略已销毁的行；未销毁时执行 `Destroy()`、`Discard(true)` 和 `Notify_PointsUsed()`；只在确实位于 StartingThings 列表时更新对应列表，不再为正常地图物品记录 “Thing was not found ...”；Pregame 调用 `TabWorker_EquipmentLoot.ClearCaches()`，游戏内调用 `ColonyInventory.RecacheItems()` 重建 Items 列表及四张表格。
- **与原版的关系：** 返回 `false`，原闭包不会再次执行，从而避免重复销毁、重复 Discard 和虚假的查找错误。

### DL-02 已丢弃对象的 Discard 警告

- **首次处理版本：** 1.6.0。
- **当前源码：** [`Source/PawnDeletionPatches.cs`](Source/PawnDeletionPatches.cs)。
- **安装入口与补丁方法：** `InstallDiscardGuardPatches` 安装 `DiscardAlreadyDiscardedPrefix`（prefix）。
- **目标：** `Verse.Thing.Discard(bool)` 和 `Verse.Pawn.Discard(bool)`。
- **当前实现：** Pawn Editor 的 Gear/Loot 删除按钮会先 `Destroy()` 再 `Discard(true)`。带 `DiscardOnDestroyed` 的物品在销毁时已经丢弃，第二次调用只产生 “Tried to discard ... whose state is -3.”。当前前缀在对象已经 `Discarded` 时直接返回 `false`，让调用成为静默无操作。
- **影响范围：** 全游戏使用 `Thing.Discard` 或 `Pawn.Discard` 的调用，不限于编辑器。其他状态仍走原方法。

### DL-03 Pawn 删除、刷新与空尸体

- **首次处理版本：** 1.6.0；1.8.0 调整删除后的重缓存；1.8.1 处理死亡 Pawn 的空尸体。
- **当前源码：** [`Source/PawnDeletionPatches.cs`](Source/PawnDeletionPatches.cs)。
- **安装入口：** `InstallPawnDeletionPreparationPatches`。
- **补丁方法与目标：**
  - `PreparePawnBeforeDeletePrefix`（prefix）→ `PawnLister.OnDelete(Pawn)` 和 `PawnEditor.PawnEditor.DeletePawn(Pawn, List<Pawn>)`。
  - `ClosurePawnDeletePrefix`（prefix）和 `RefreshEditorAfterPawnDeletePostfix`（postfix）→ `TabWorker_FactionOverview`、`TabWorker_AnimalMech` 中 3 个删除闭包；安装时通过闭包的 `pawn` 字段和 IL 中的 `Thing.Discard(bool)` 调用来定位，数量不是 3 会抛出安装错误。
- **当前实现：** `PreparePawnForDiscard` 让对象进入原版 `Discard()` 能接受的状态：先从商队和容器移除，调用 `Destroy(DestroyMode.Vanish)`，从 `WorldPawns` 移除，然后交给调用方原有的 `Discard()` 完成一次清理。若目标是装在 `Corpse` 里的死亡 Pawn，`DestroyCorpseOfDeletedPawn` 会先把已经变空的尸体从地图、坟墓、商队或容器中取出并销毁，再标记殖民者栏需要刷新，避免地图和检查面板持续抛出空引用。
- **刷新边界：** 只有 FactionOverview 和 AnimalMech 的删除闭包带 `DoRecache()` 后缀，它们已经先移除了自己的行。游戏内左侧列表只安装准备前缀，不在 `OnDelete` 内重建列表，原因见 DL-04。
- **历史：** 1.6.0 曾给游戏内左侧删除 lambda 安装重缓存后缀，1.8.0 移除以修复确认回调的索引问题；1.8.1 增加空尸体清理。现在的代码仍故意不给该 lambda 加重缓存后缀。

### DL-04 删除确认回调与列表索引

- **首次处理版本：** 1.8.0（修复 1.6.0 引入的重缓存回归）。
- **当前源码：** [`Source/PawnDeletionPatches.cs`](Source/PawnDeletionPatches.cs)。
- **补丁名：** 无独立补丁。当前实现是移除了游戏内左侧列表删除路径上的 `DoRecache()` 后缀。
- **原来的问题：** `Dialog_Confirm` 打开时捕获了列表行索引，确认删除后仍要用这个索引移除行。若 `PawnLister.OnDelete` 返回后立刻重缓存列表，索引会失效，回调可能删掉另一个仍然活着的 Pawn、移动 Colony/Caravan/World 标题，或抛出 `ArgumentOutOfRangeException`。勾选 “Don't ask again” 时，异常还会在 `Close()` 前中断，留下已经删了 Pawn 却仍然打开的确认框；再点确认会在 `RemoveFromList` 中以索引 -1 报错。
- **当前行为：** 左侧列表由 Pawn Editor 自己的确认回调按原索引更新；准备删除的 prefix 仍在，删除后的重缓存只保留在已经移除自身行的 FactionOverview 和 AnimalMech 回调中。若以后重新给左侧删除 lambda 加同步 `DoRecache()` 后缀，这个问题会回来。

### DL-05 单边关系的容错清理

- **首次处理版本：** 1.6.0。
- **当前源码：** [`Source/RelationsCleanupPatch.cs`](Source/RelationsCleanupPatch.cs)。
- **安装入口与补丁方法：** `InstallRelationsCleanupPatch` 安装 `TryRemoveDirectRelationPrefix` 和 `ClearAllRelationsPrefix`（均为 prefix）。
- **目标：** `Pawn_RelationsTracker.TryRemoveDirectRelation(PawnRelationDef, Pawn)` 和 `Pawn_RelationsTracker.ClearAllRelations()`。
- **当前实现：** 读取 `pawn`、`directRelations`、`pawnsWithDirectRelationsWithMe` 等私有字段。`TryRemoveDirectRelationPrefix` 在关系方向正常且对侧 tracker 存在时放行原方法；只有在 tracker 为空、反射关系缺失或需要的互惠项不存在时，才自己移除并逐项通知。`ClearAllRelationsPrefix` 总是用自己的容错实现替换原方法：处理单边条目、空 tracker、空 Pawn，清理虚拟关系引用，并逐项移除对侧关系。正常情况下尽量保持原版行为，主要差异是不因缺失的互惠项或空 tracker 抛出空引用。
- **影响范围：** 全游戏的关系清理，不限于编辑器删除流程。

## 界面、年龄与分类

### UI-01 动物/机械体年龄显示

- **首次处理版本：** 1.4.0。
- **当前源码：** [`Source/AgeBufferPatch.cs`](Source/AgeBufferPatch.cs)。
- **安装入口与补丁方法：** `InstallAnimalMechAgeBufferPatch` 安装 `AnimalMechAgeBufferPrefix`（prefix）。
- **目标：** `PawnEditor.TabWorker_Bio_AnimalMech.DrawTabContents(Rect, Pawn)`。
- **当前实现：** 读取同一个 tab worker 的私有字段 `ageBiologicalBuffer`。tab worker 会被整个会话复用，原版切换 Pawn 时会重读年龄，但数字输入框仍显示旧缓冲区。补丁用 `ConditionalWeakTable` 记住每个 worker 上一次绘制的 Pawn，只在 Pawn 引用变化时把缓冲区清为 `null`；编辑同一个 Pawn 的过程中保留用户尚未提交的部分输入。
- **加载路径：** `ClearAnimalMechAgeBuffers()` 由 TB-03 在文件加载完成后调用，处理“同一个 Pawn 被就地覆盖，引用没变但年龄已变”的情况。

### UI-02 动物/机械体负年龄

- **首次处理版本：** 1.4.0。
- **当前源码：** [`Source/AnimalMechAgeLimitPatch.cs`](Source/AnimalMechAgeLimitPatch.cs)。
- **安装入口与补丁方法：** `InstallAnimalMechAgeLimitPatch` 安装 `AnimalMechAgeLimitPrefix`（prefix）。
- **目标：** `PawnEditor.TabWorker_Bio_AnimalMech.SetAge(Pawn, float)`。
- **当前实现：** 原版减年龄按钮没有下限。前缀在参数小于 0 时把它改成 0，并显示消息键 `PawnEditorUnofficialFix.AgeCannotBeNegative` 的提示；随后原 `SetAge` 正常写入年龄并清空年龄输入缓冲，避免之后计算负数周期时报错。

### UI-03 No Faction 分类限制

- **首次处理版本：** 1.5.0。
- **当前源码：** [`Source/NoFactionCategoryPatch.cs`](Source/NoFactionCategoryPatch.cs)。
- **安装入口与补丁方法：** `InstallNoFactionCategoryFix` 安装 `NoFactionCategoryGuardPrefix`（prefix）和 `NoFactionCategoryOptionPostfix`（postfix）。
- **目标：**
  - `PawnEditor.PawnEditor.DoRecache()`、`RecachePawnListWithNoFactionPawns()`、`CheckChangeTabGroup()`。
  - `PawnEditor.PawnEditor` 中 `DoLeftPanel` 的分类菜单选项工厂闭包，返回 `FloatMenuOption(PawnCategory)`；由 `FindNoFactionCategoryOptionFactory` 定位。
- **当前实现：** 无派系列表只会返回 Human，但原版 `CheckChangeTabGroup` 仍按所选分类切换标签组，因此能在 No Faction 下用 Animals/Mechs 的 Bio 页编辑 Human，并落到错误的存档目录。现在当 `selectedFaction == null` 时，三个入口前都强制 `selectedCategory = Humans` 并关闭 `showFactionInfo`；分类菜单后缀把非 Humans 的选项设为 `Disabled`，让 Animals 和 Mechs 灰显且不可点击。选择 No Faction 时会离开派系概览。

### UI-04 DevButton 开关

- **首次处理版本：** 1.6.1；当前实现始于 1.6.3。
- **当前源码：** [`Source/DevButtonTogglePatch.cs`](Source/DevButtonTogglePatch.cs)。
- **安装入口与补丁方法：** `InstallDevButtonTogglePatch` 安装 `CloseWindowsBecauseClickedPrefix`（prefix）和 `AddWindowPrefix`（prefix）。
- **目标：** `Verse.WindowStack.CloseWindowsBecauseClicked(Window)` 和 `Verse.WindowStack.Add(Window)`。
- **当前实现：** 编辑器启用点击窗口外关闭，而调试工具栏按钮位于编辑器下方。按下按钮会先关闭编辑器，松开时按钮又新建一个。前缀会在 `MouseDown` 时记录“这次按下命中了调试工具栏窗口且当时有打开的编辑器”；工具栏窗口 ID 固定为 `-1593759361`。当同一流程的松开事件调用 `Add(Dialog_PawnEditor_InGame)` 时，如果事件类型是按钮消费后的 `Used`（或未消费的 `MouseUp`），就不添加新窗口；下一次按下会先清除待处理状态。键盘快捷键等不是这次点击的松开，不会被抑制。
- **历史：** 1.6.1 尝试在按钮动作处判断鼠标松开，但点击已经先关掉编辑器；1.6.2 的尝试没有成功。1.6.3 改为在按下控制关闭窗口的路径记录状态，并在添加窗口时抑制同一次点击引起的重开；这也是当前代码。

### UI-05 No Faction 列表中的无派系机械体

- **首次处理版本：** 1.9.0。
- **当前源码：** [`Source/NoFactionHumanListPatch.cs`](Source/NoFactionHumanListPatch.cs)。
- **安装入口与补丁方法：** `InstallNoFactionHumanListFix` 安装 `NoFactionHumanListPostfix`（postfix）和 `CreateLocationTablesPrefix`（prefix）。
- **目标：** `PawnEditor.Utils.PawnEditor_PawnsFinder.GetHumanPawnsWithoutFaction()` 和 `PawnEditor.TabWorker_FactionOverview.CreateLocationTables(List<Pawn>, List<string>)`。
- **根本原因：** `GetHumanPawnsWithoutFaction()` 只排除了普通动物，仍然返回无派系的机械体；机械体通常没有 `Name`（存档中为 `<name IsNull="True" />`）。No Faction 刷新调用 `CreateLocationTables` 时会执行 `pawns[i].Name.ToStringFull`，因此抛出 `NullReferenceException`。异常让 `needToRecacheNullFactionPawns` 保持为 `true`，左侧面板下一帧再次刷新，形成每帧一次的报错，并阻止编辑器界面绘制。该问题在存在无派系机械体的存档中即可触发，不需要其他 Mod 的代码报错。
- **当前实现：** 后缀把无派系列表过滤为有 `Name` 的 `RaceProps.Humanlike` Pawn，与 UI-03 将 No Faction 限制在 Humans 分类的行为一致，也避免了之后选中机械体时套用 Humanlike 标签页。前缀只在参数存在空 Pawn、空 `Name`、空 `sections` 或 `sections` 短于 Pawn 列表时，改用仍然对齐的过滤副本；原方法随后按原逻辑构建表格。正常参数不受影响。
- **影响范围：** 仅 Pawn Editor 的无派系列表刷新和派系概览表格构建。

### UI-06 生命值页的空贴图警告

- **首次处理版本：** 1.9.0。
- **当前源码：** [`Source/HealthIconPatch.cs`](Source/HealthIconPatch.cs)。
- **安装入口与补丁方法：** `InstallHealthIconPatch` 安装 `HealthIconDrawerPrefix`（prefix）。
- **目标：** `PawnEditor.TabWorker_Health+<>c__DisplayClass9_1.<GetRows>b__0(Rect)`，即生命值表格第 0 列（状态图标）的编译器生成闭包。`FindHealthIconDrawer` 按“闭包持有 Hediff 字段、方法名包含 GetRows、接收一个 Rect、IL 中调用 `GUI.DrawTexture`”定位，不依赖固定的 DisplayClass 编号。
- **根本原因：** 原绘图闭包在 Hediff 不流血时无条件执行 `GUI.DrawTexture(iconsRect, hediff.StateIcon.texture)`。没有状态图标的 Hediff 的 `StateIcon` 是 `TextureAndColor.None`，贴图为空，于是每个这样的行在每个 GUI pass 都记录一次 `[UnityDebug] null texture passed to GUI.DrawTexture`，足以在数秒内刷到日志上限。
- **当前实现：** 前缀只在该 Hediff 不流血且 `hediff.StateIcon.HasValue` 为 false 时返回 `false`，跳过一次空贴图绘制；流血 Hediff 的流血图标和拥有状态图标的 Hediff 继续使用原闭包绘制，行为不变。这等价于原版 `HealthCardUtility` 在绘制前对 `TextureAndColor.HasValue` 的检查。
- **影响范围：** 仅 Pawn Editor 生命值页的状态图标列，不修改 Hediff 或原版生命值面板。

### UI-07 删除 Trait 时的元素栈重入

- **首次处理版本：** 1.9.1。
- **当前源码：** [`Source/ElementStackReentrancyPatch.cs`](Source/ElementStackReentrancyPatch.cs)。
- **安装入口与补丁方法：** `InstallElementStackReentrancyPatch` 为两个开放泛型目标安装 `ElementStackReentrancyPrefix`（prefix）和 `ElementStackReentrancyFinalizer`（finalizer）。
- **目标：** `Verse.GenUI.DrawElementStack<T>` 和 `Verse.GenUI.DrawElementStackVertical<T>`。
- **根本原因：** 这两个方法把临时布局列表存放在私有静态字段 `tmpRects` 和 `tmpRects2` 中，因此不是可重入的。Pawn Editor 的 Trait 列表在 `DrawElementStack` 的绘制回调内调用 `TraitSet.RemoveTrait`；删除过程中触发的其他界面逻辑会再次绘制元素栈，内层调用清空外层仍在遍历的静态列表。外层回到循环末尾执行 `list.RemoveAt(0)` 时列表已经为空，于是抛出 `ArgumentOutOfRangeException`。异常从 `DoLeft` 逸出，跳过 `Widgets.EndScrollView()`，随后记录 `Mouse position stack is not empty. There were more calls to BeginScrollView than EndScrollView. Fixing.`。
- **当前实现：** 前缀用线程内的深度计数识别嵌套调用。最外层调用完全沿用原版静态列表；只有内层调用会保存外层列表引用，并把静态字段临时替换为新列表。终结器在正常返回或异常退出时恢复外层列表并减少深度，因此正常绘制的结果和布局不变。横向和纵向方法共用 `tmpRects`，所以两者都安装。
- **影响范围：** 全游戏所有 `GenUI.DrawElementStack<T>` 和 `DrawElementStackVertical<T>` 调用；无嵌套时沿用原版静态列表，发生嵌套时才为内层调用分配两个临时列表。
- **维护备注：** 1.9.1 初版只安装本项，实际删除 Trait 时仍在同一调用点报错，因此 1.9.1 又加入了 UI-08，从 Pawn Editor 的删除流程避免在绘制回调内触发重入。本项保留为通用的元素栈重入防护。

### UI-08 Trait 删除延迟到绘制结束

- **首次处理版本：** 1.9.1。
- **当前源码：** [`Source/TraitDeletionDeferralPatch.cs`](Source/TraitDeletionDeferralPatch.cs)。
- **安装入口与补丁方法：** `InstallTraitDeletionDeferralPatch` 为 `PawnEditor.TabWorker_Bio_Humanlike.DoLeft` 安装 `TraitDeferralDoLeftPrefix`（prefix）和 `TraitDeferralDoLeftFinalizer`（finalizer），并安装 `DeferredTraitRemovePrefix`（prefix）与 `DeferredNotifyPointsPrefix`（prefix）。
- **目标：**
  - `PawnEditor.TabWorker_Bio_Humanlike.DoLeft(Rect, Pawn)`。
  - `RimWorld.TraitSet.RemoveTrait(Trait, bool)`。
  - `PawnEditor.PawnEditor.Notify_PointsUsed(float?)`。
- **根本原因：** Trait 列表由 `GenUI.DrawElementStack` 绘制，而每行的删除按钮在绘制回调中直接调用 `TraitSet.RemoveTrait` 和 `PawnEditor.Notify_PointsUsed`。这会在绘制遍历尚未结束时修改特质集合、触发额外界面逻辑，并导致元素栈重入。仅给 `GenUI` 加通用防护仍未能覆盖实际调用路径。
- **当前实现：** `DoLeft` 前缀记录当前 Pawn 的 `TraitSet` 并清空本帧队列。`DoLeft` 期间针对该 `TraitSet` 的 `RemoveTrait` 会进入队列并跳过原方法；紧跟在删除按钮后的 `Notify_PointsUsed` 也只在有排队删除时被抑制。`DoLeft` 终结器先清空守卫，让真实调用走原方法；随后按原顺序应用排队的删除，并统一调用一次 `Notify_PointsUsed`。正常返回和异常退出都会执行清理。
- **行为差异：** 删除按钮点击后，当前这一帧的左侧列表仍按删除前的特质绘制，下一帧显示删除结果；删除操作本身和积分更新不会丢失。
- **影响范围：** 仅在 `PawnEditor.TabWorker_Bio_Humanlike.DoLeft` 绘制同一个 Pawn 的 `TraitSet` 期间延迟删除；其他时间和其他 Pawn 的 `TraitSet.RemoveTrait` 仍直接执行。

## Ideology 职位

### ID-01 无派系角色持有者改派系

- **首次处理版本：** 1.5.0。
- **当前源码：** [`Source/PreceptRoleFactionPatch.cs`](Source/PreceptRoleFactionPatch.cs)。
- **安装入口与补丁方法：** `InstallPreceptRoleNullOldFactionFix` 安装 `PreceptRoleSingleMemberChangedFactionPrefix`（prefix）。
- **目标：** `Precept_RoleSingle.Notify_MemberChangedFaction(Pawn, Faction, Faction)`。
- **当前实现：** 无派系 Pawn 如果已经持有 Ideology 角色，改变派系时 `Pawn.SetFaction` 会走到这里；原版直接读取 `oldFaction.IsPlayer`，旧派系为空就会抛出空引用，令编辑器在保存新 `selectedFaction` 和重缓存前中断。前缀只在第二个参数 `oldFaction` 为 `null` 时跳过原方法（基类通知为空，只有旧派系是玩家派系才需要解除角色）；旧派系非空时仍执行原逻辑。
- **影响范围：** 全游戏的角色派系变更通知，不只编辑器发起的操作。

### ID-02 无效的 Ideology 职位分配

- **首次处理版本：** 1.5.1；1.5.2 起覆盖完整的 `ValidatePawn` 条件。
- **当前源码：** [`Source/RoleAssignmentGuardPatch.cs`](Source/RoleAssignmentGuardPatch.cs)。
- **安装入口与补丁方法：** `InstallRoleAssignmentGuardPatch` 安装 `RoleOptionAssignmentGuardPostfix`（postfix）。
- **目标：** `TabWorker_Bio_Humanlike.DoGroups` 中的职位菜单选项工厂闭包，返回 `FloatMenuOption(Precept_Role)`；由 `FindRoleOptionFactory` 定位。
- **当前实现：** 原版列出 `Ideo.cachedPossibleRoles` 时没有检查 `Precept_Role.ValidatePawn`。后缀包装每个选项的 action：通过 `RoleAssignmentRejectionKey` 调用原版 `Precept_Role.ValidatePawn(Pawn)`，并区分不满足条件的原因；拒绝时点击只显示提示、不改角色，设置对应 tooltip。点击时会重新检查，因为打开菜单后 Pawn 的状态可能已经变化。当前已经是该角色的选项保持原有无操作；验证通过的 Pawn 仍执行原 action，`None` 仍可清除已有职位。
- **提示消息键：** `RoleRequiresLiving`、`RoleRequiresFaction`、`RoleRequiresFreeColonist`、`RoleRequirementsNotMet`、`RoleNotAllowed`，都在 `PawnEditorUnofficialFix.` 前缀下，文本位于 [`Languages/English/Keyed/PawnEditorUnofficialFix.xml`](Languages/English/Keyed/PawnEditorUnofficialFix.xml) 和 [`Languages/ChineseSimplified/Keyed/PawnEditorUnofficialFix.xml`](Languages/ChineseSimplified/Keyed/PawnEditorUnofficialFix.xml)。
- **历史：** 1.5.1 先阻止无派系 Pawn 被分配角色；1.5.2 扩展到死亡/已销毁、非自由非奴隶殖民者以及角色要求不满足等情况，并移除了源码中的英文回退常量，消息只从 keyed 文件读取。

## 复制与粘贴

### CP-01 衣物、装备和物品栏复制

- **首次处理版本：** 1.6.0。
- **当前源码：** [`Source/CopyPastePatch.cs`](Source/CopyPastePatch.cs)。
- **安装入口与补丁方法：** `InstallCopyPastePatch` 安装 `PastePrefix`（prefix）并缓存 `PawnEditor.PawnEditor` 的静态字段 `clipboard`。
- **目标：** `PawnEditor.PawnEditor.Paste(Pawn)`。
- **当前实现：** 原方法先销毁目标物品栏，再遍历已经变空的目标物品栏而不是剪贴板，所以物品永远粘不进去；把 Pawn 粘贴到自己身上会先销毁自己的衣物和装备；Faction Animal/Mech 的 Animal 行 Paste 又清错 `mechTable`。前缀先快照剪贴板源列表，跳过空来源和粘贴到自身，再分别替换目标的衣物（保留锁定标记）、装备和物品栏内容，物品使用与 Pawn Editor 相同的克隆方式（制造、转移耐久、调用每个 comp 的 `PostSplitOff`）。操作结束后清理 Pawn 和 Faction 直接持有的表格缓存。
- **范围：** 剪贴板只包含衣物、装备和物品栏，不包含特质、基因、技能等 Pawn 数据；这是 Pawn Editor 的剪贴板设计，本补丁没有扩展它。

## 维护提示

- 本 Mod 是独立的运行时补丁，不修改 Pawn Editor 的文件或程序集；原版更新后先核对上表中的目标方法和私有成员是否仍存在。
- 多处补丁依赖编译器生成的闭包和私有字段：颜色回调、Items 删除、职位菜单、分类菜单、FactionOverview/AnimalMech 删除，以及关系清理的内部字段。安装器在找不到预期结构时会抛出异常或记录失败，不能仅凭“编译通过”判断升级后仍然兼容。
- 有些目标位于原版全局方法上：`Scribe_References.Look<T>`（SL-01）、`Thing.Discard`/`Pawn.Discard`（DL-02、DL-03）、`Pawn_RelationsTracker`（DL-05）、`WindowStack`（UI-04）和 `Precept_RoleSingle.Notify_MemberChangedFaction`（ID-01）。排查与其他 Mod 的冲突时要先看这些位置。
- TB-01、TB-02、TB-03 都涉及表格，但职责不同：打开时显式清缓存、显示时自动重取行、完整加载后重建非表格状态。不要只因为名字相近就把三项合成一个。
