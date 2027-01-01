# Pawn Editor Unofficial Fix

由 DeepSeek-V4.1-Flash-1214 制作。

[Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) 的非官方 RimWorld 1.7 Harmony 修复补丁。

> 本补丁不是 Pawn Editor 的修改版本，且与 Pawn Editor 原作者无关，未获得其认可或担保。

[English](README.md)

## 简介

本补丁修复了 Pawn Editor 原本的各种 Bug。现在你可以正常保存 Pawn 的属性和偏爱颜色、修改 Pawn 的想法、在动物和机械体页面切换 Pawn 时看到正确的年龄、让无派系 Pawn 保持在 Humanlike 分类页面、阻止原版规则不允许的 Ideology 职位分配、让编辑器表格随就地修改同步刷新、删除 Pawn 时不再出现列表错位或异常、在打开编辑器时刷新 Gear 和派系页面，以及加载 Pawn 或 Colony 后刷新编辑器页面。

## 修复内容

- **Pawn 引用保存/加载**：Pawn Editor 的内联引用钩子只附加到 `Scribe_References.Look<ILoadReferenceable>()`，而 RimWorld 调用的是封闭实例化，例如 `Look<Faction>()`、`Look<Pawn>()` 和 `Look<Ideo>()`。在 RimWorld 1.7 的 Harmony 3 环境下，这些调用会绕过该钩子，因此派系、文化、政策、关系和社会想法会被保存为裸 LoadID，并在加载时变为 null 或随机对象。本补丁将 Pawn Editor 的现有逻辑附加到该开放泛型方法上，从而覆盖所有 `T : ILoadReferenceable`。
- **加载时文化确信度**：嵌套的 `Pawn_IdeoTracker` 实例会在顶层 Pawn 之前解析 `"__FACTIONIDEO"`，此时 Pawn Editor 的 `currentPawn` 为 null。原版随后会分配一个随机回退文化，并随机化认可度。本补丁会回退到当前正在加载的 Pawn。
- **Thought 删除**：Thought 行的删除按钮没有绑定到该行所属的组。点击任意行都会读取共享的静态 `NeedsCardUtility.thoughtGroup` 列表，而该列表在 `GetRows()` 之后只包含最后一个组。加载后，它还可能包含旧的 `Thought_Memory` 对象，从而产生 `Tried to remove memory thought ... but it's not here` 错误。现在每一行都会删除自己捕获的组。
- **重新打开编辑器时表格缓存过期**：Pawn Editor 的 `UITable` 只在目标的 `GetHashCode()` 发生变化时才会重新生成行。编辑器中的表格通常由 `TabWorker<T>.Notify_OpenedDialog()` 在打开时清理，但直接持有 `UITable` 的页签并不继承 `TabWorker_Table<T>`，也没有在 `Notify_Open` 中清缓存：包括 `TabWorker_Gear`（Apparel、Equipment、Possessions）以及派系页面的 `TabWorker_EquipmentLoot`（物品、装备、起始物品、散落物）、`TabWorker_AnimalMech`（动物、机械体）和 `TabWorker_FactionSettlements`（定居点）。因此重新打开编辑器时，这些页面仍显示关闭编辑器前缓存的旧行。本补丁会在 Pawn Editor 通知编辑器已打开时，清除这些页签所持有的全部表格缓存。
- **就地修改后表格行不刷新**：`UITable<T>` 只在目标的 `GetHashCode()` 发生变化时才重建行。因此对同一个 Pawn 或 Thing 进行就地修改后，游戏状态虽然已经改变，表格显示仍停留在旧值；例如 Gear 页的 Quick actions > Repair all 修改了装备耐久度，但 Hitpoints 列还显示旧数值。本补丁现在会在每次绘制该表格的 GUI pass 前清除每个表格缓存的目标对象，让编辑器使用的每个 `UITable<T>` 在每次绘制时都根据当前状态重建行。刷新刻意不依赖 `Event.current.type == Repaint`，因为这个判断在 RimWorld 1.7 上会让 Gear 页仍然不刷新。这样直接从表格本身一次性解决，不需要给每个编辑操作补上 `ClearCache()`。由于 Harmony 3 不能直接给开放泛型的 `UITable<T>` 类型打补丁，本补丁会找出编辑器实际使用的每个封闭 `UITable<T>` 类型，并使用该封闭类型自己的 `target` 字段分别安装刷新逻辑。
- **加载后编辑器表格缓存过期**：Pawn Editor 会原地覆盖选中的 Pawn，加载 Colony 时也会原地覆盖地图。旧的加载后修复在 `ScribeLoader.FinalizeLoading` 时清缓存，但那时 `Map.FinalizeLoading` 还没有生成加载的 Thing 和 Pawn，而且没有重建 `ColonyInventory`（游戏内物品列表）、左侧 Pawn 列表和派系概览表格。表格行仍绑定着被替换地图中已销毁的 Thing，点击删除就会依次出现 `Tried to destroy already-destroyed thing ...`、`Tried to discard ... whose state is ...` 和 `Thing was not found in near, far, or starting things.`。本补丁现在会在整个文件加载完成后才刷新：重建游戏内的 `ColonyInventory`、调用 `PawnEditor.DoRecache()` 重建 Pawn 列表和派系概览表格、清除所有表格缓存（无需切换 Pawn，Thoughts、Gear 和派系页面都会刷新），并重置动物和机械体的年龄输入缓冲区。
- **Items 页删除物品**：游戏内“Equipment & Scattered Loot”页的 Items 表格读取 `ColonyInventory` 缓存的地图 Thing 快照。它的删除按钮销毁了行内的 Thing，却只清空表格缓存、没有重建该快照；被销毁的 Thing 仍留在列表里，下一次绘制又会出现，再次点击删除就会依次报 `Tried to destroy already-destroyed thing ...`、`Tried to discard ... whose state is ...` 和 `Thing was not found in near, far, or starting things.`。它还会把每次删除都拿到预游戏的起始物品列表里查找，因此即使删除的是游戏内的有效物品也会报“not found”。本补丁忽略已销毁的行、只对确实在起始列表中的 Thing 更新列表，并在游戏内删除后重建 `ColonyInventory`。
- **重复的 Discard 警告**：Pawn Editor 的 Gear 和 Equipment/Loot 删除按钮先调用 `Destroy()` 再调用 `Discard(true)`。对于 `ThingDef` 开启了 `DiscardOnDestroyed` 的物品，`Destroy()` 已经将其 discard，第二次调用就会报 `Tried to discard ... whose state is -3.`。现在 `Thing.Discard` 和 `Pawn.Discard` 对已 discard 的目标静默返回。
- **删除 Pawn**：Pawn Editor 的删除按钮直接对仍在地图上（状态 0）、已 despawn/世界 Pawn（状态 -1）或容器中的 Pawn 调用 `Discard()`。RimWorld 只接受对已 Destroy（状态 -2）的 Thing 调用 `Discard()`，所以这些调用只会报 `Tried to discard ... whose state is 0/-1.`，Pawn 并没有被删除，因此派系 Animal/Mech 页的删除按钮和左侧列表看起来都没有效果。本补丁现在按原版方式准备 Pawn（移出商队/容器、`Destroy(DestroyMode.Vanish)`、从 `WorldPawns` 移除），再让原有的 `Discard()` 完成一次正常清理。如果要删除的是装在 `Corpse` 里的死亡 Pawn，还会把清空后的尸体从地图/坟墓/商队/容器中取出并销毁，并标记殖民者栏需要刷新；否则留在地图上的空尸体会让 `Corpse.DynamicDrawPhaseAt`、`Corpse.GetInspectString` 以及选中尸体的检查面板每帧抛出 `NullReferenceException`。FactionOverview/AnimalMech 页的删除回调会在它们移除自己的行之后调用 `PawnEditor.DoRecache()`。游戏内左侧列表故意不在删除 lambda 内重建列表，因为它的确认回调还要用打开窗口时记录的索引移除该行（见下一条）。
- **删除确认窗口异常与窗口不消失**：游戏内左侧列表的删除 lambda 曾经在 `PawnLister.OnDelete` 返回后立刻重建编辑器列表，而 Pawn Editor 的 `Dialog_Confirm` 回调随后还要用打开窗口时记录的索引把该行从列表中移除。在 `OnDelete` 内重建列表会使这个索引失效：回调可能从列表中删掉另一个仍然活着的 Pawn（实际还在游戏里，却从编辑器列表消失）、让 Colony/Caravan/World 分组标题错位，或者抛出 `ArgumentOutOfRangeException`。勾选“不再询问”后，`Dialog_Confirm.PostOpen` 会自动确认下一次删除；此时异常会在 `Close()` 之前中断它，导致 Pawn 已经被删除但窗口仍然不消失，再次点击确认又会在 `PawnLister.RemoveFromList` 中因索引为 -1 抛错。该重建列表的后缀补丁已移除。左侧列表仍由 Pawn Editor 自己的回调更新；FactionOverview/AnimalMech 的回调保留重建，因为它们在移除自己的行之后才执行。
- **Colony/Caravan/World 列表错位**：`PawnLister.UpdateCache` 会依次加入地图上的 Pawn、商队中的 Pawn、以及全部世界 Pawn。商队成员本身也是世界 Pawn，因此每个商队成员都会被加入两次。`PawnLister.AddPawn` 在基类发现 Pawn 已存在并跳过之前，就先向 `locations` 和 `sections` 追加了条目，导致这些平行列表与 `pawns` 逐渐错位：分组标题可能显示在错误的 Pawn 行上方，删除、排序和传送也可能操作到错误的位置条目。新前缀会在 Pawn 已在列表中时跳过 `AddPawn`，保持 pawns、locations、sections 一一对应。
- **关系清理崩溃**：加载 Colony 后删除 Pawn 时，如果关系是单边的或指向 `relations` 为 null 的 Pawn，`Pawn_RelationsTracker.ClearAllRelations` / `TryRemoveDirectRelation` 会抛出 `NullReferenceException`。这两个方法现在能容忍缺失的互为关系和 null 的 tracker，数据正常时行为与原版一致。
- **复制/粘贴**：`PawnEditor.Paste` 清空目标背包后遍历的是已被清空的目标背包而不是剪贴板的背包，所以物品永远粘贴不过去；把 Pawn 粘贴到自己身上会先销毁自己的衣物/装备；派系 Animal/Mech 页 Animal 行的 Paste 按钮清空的是 `mechTable` 而不是 `animalTable`。本补丁改为从剪贴板复制、先快照源列表、跳过自身粘贴，并在粘贴后清理 Gear/派系表格缓存。注意 Pawn Editor 的剪贴板只包含衣物、装备和背包物品，不复制特性、基因或技能。
- **动物和机械体的年龄显示**：动物和机械体的 Bio 页把年龄输入框显示的文字保存在标签页实例的 `ageBiologicalBuffer` 中，而这个实例在整个会话期间会被复用。切换 Pawn 时，数值虽然已经从新 Pawn 重新读取，但 `Widgets.TextFieldNumeric` 仍会优先显示非空的缓冲区，也就是上一个 Pawn 的年龄；只有 </> 按钮和 `SetAge` 会清空它，所以年龄要修改后才会变。本补丁会在该页为另一个 Pawn 绘制时清空旧缓冲区（同一个 Pawn 连续编辑时不清理，以免打断输入），并在加载文件后也重置一次。
- **动物和机械体的年龄下限**：负数年龄会被改回 0，并提示年龄不能为负，避免之后出现 `Tried to calculate period for negative ticks` 报错。
- **无派系分类**：Pawn Editor 的无派系列表只通过 `PawnEditor_PawnsFinder.GetHumanPawnsWithoutFaction()` 获取无派系 Pawn，且从不按分类过滤该列表，但 `CheckChangeTabGroup` 仍按 `selectedCategory` 选择 Animal/Mech 页签组。因此在选择 No Faction 后再切到 Animals 或 Mechs，会用动物和机械体的 Bio 页（年龄、性别、训练、羁绊）显示和编辑一个无派系 Human，保存和读取也会落到 Animal/Mech 的文件夹。本补丁在无派系时强制使用 Humans 分类、在左侧分类下拉框中禁用 Animals 与 Mechs 选项，并在选择 No Faction 时退出派系概览。
- **Ideology 职位与派系切换**：如果无派系 Pawn 已经持有 Ideology 职位（例如来自旧版本修复生效期间保存的文件），修改该 Pawn 的派系时，`Pawn.SetFaction` 会调用 `Precept_RoleSingle.Notify_MemberChangedFaction`，而原版代码直接访问 `oldFaction.IsPlayer`；旧派系为 null 时会抛出 `NullReferenceException`。异常会让 Pawn Editor 的派系切换回调在保存新派系和刷新页面之前中断，因此 Pawn 的派系虽然已经改变，编辑器却仍停在 No Faction，必须再选一次派系才会切换。本补丁在旧派系为 null 时跳过该通知（基类通知为空，解除职位的分支只适用于玩家派系），让 `SetFaction` 正常完成，编辑器也能切换到新派系。
- **无效的 Ideology 职位分配**：Pawn Editor 直接列出 `Ideo.cachedPossibleRoles` 中的全部职位，不检查 `Precept_Role.ValidatePawn`。因此给原版规则拒绝的 Pawn 选择职位时，`Precept_RoleSingle.Assign` 会记录 `Invalid pawn assigned to ... role`，却仍然写入职位；随后同一项校验又会在 `RecacheActivity` 或加载时把职位移除。本补丁包装 Pawn Editor 职位菜单项的动作，并直接复用原版 `Precept_Role.ValidatePawn`：校验不通过时，点击职位会显示原因并跳过本次分配。覆盖的情况包括无派系、死亡或已销毁、玩家派系中不是自由非奴隶殖民者，以及不满足职位要求的 Pawn。职位菜单和 `None` 选项仍然可用，符合原版规则的 Pawn 不受影响。
- **偏爱颜色保存**：Pawn Editor 的偏爱颜色回调把选中的颜色写入共享的 `ColorDef.color`，而不是改变 `pawn.story.favoriteColor` 所引用的 `ColorDef`。由于 `Pawn_StoryTracker` 只保存所引用 def 的名称，该编辑在重载/重启后会消失，并在本次会话剩余时间内影响其他使用该 def 的 Pawn。本补丁将匹配的 `ColorDef` 赋给 `pawn.story.favoriteColor`，而不修改共享 def；匹配通过游戏的 `IndistinguishableFrom` 比较进行（颜色冲突时优先 `Misc`/`Ideo`）。如果没有已加载的 `ColorDef` 与之匹配，本补丁会创建一个仅存在于运行时的 `ColorDef`，把 RGBA 数值编码进它的 defName，并在读取 `favoriteColorDef` 时按名称解析回来。因此任意自定义颜色都能在 Pawn Editor 文件以及正常游戏存档中保存和重载。
- **编辑器已打开时的 DevButton**：Pawn Editor 在调试工具栏中的按钮每次点击都会新建一个编辑器。编辑器启用了点击外部关闭，所以在编辑器已打开时按下按钮会先关闭编辑器，松开时按钮又把它重新打开。本补丁会抑制同一次工具栏点击引起的重新打开，游戏内编辑器和开局角色编辑器都适用，因此此时点击该按钮只会关闭编辑器，再次点击才会打开。

## 依赖与加载顺序

- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)（`brrainz.harmony`）
- 游戏本体和 DLC
- [Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790)（`ISOREX.PawnEditor`）
- **Pawn Editor Unofficial Fix**

## 安装

将压缩包中的 `PawnEditorUnofficialFix` 文件夹解压到 `RimWorld/Mods/`，启用后排在 Pawn Editor 下方即可。

## 说明

- 本模组没有设置项，也不添加任何内容。
- 现有的 Pawn Editor 1.6 内联 XML 文件仍然兼容。
- 在 1.7 引用 bug 生效期间保存的 Pawn 文件只包含 LoadID，缺少被引用对象的数据。应用本补丁后，这些 Pawn 必须重新保存。
- 用旧版 Pawn Editor 或旧版补丁改过的“偏爱颜色”从未以新颜色写入存档，文件里仍是原来那个颜色定义的名字。更新到 1.3.0 后，请重新选择一次想要的颜色并再次保存该 Pawn。
- 自定义偏爱颜色会以 RGBA 文本保存在 `ColorDef` 引用中。读取时补丁会用原版颜色解析器解析这段文本，并还原成一个仅存在于运行时的 `ColorDef`。读取这种自定义颜色需要本补丁生效；没有本补丁时，RimWorld 会报告找不到该 `ColorDef`，偏爱颜色会变为空。预设颜色仍使用正常的 def 名称。
- 日志前缀：`[Pawn Editor Unofficial Fix]`。启动时补丁会记录各项修复（`UITable` 自动刷新、Pawn 列表重复项保护、FavoriteColor、Animal/Mech Age、No Faction 分类限制、Ideology 职位与派系切换、Ideology 职位分配拦截、Equipment/Loot 行删除、已 discard 保护、Pawn 删除准备、关系清理、Copy/Paste、DevButton 开关）是否安装成功。

## 构建

需要 .NET 10 SDK、游戏根目录下 RimWorld 1.7 的 `Assembly-CSharp.dll` 和 `UnityStubs.dll`、Harmony 3 的 `0Harmony.dll`，以及 Pawn Editor 1.7 的 `PawnEditor.dll`。

在仓库根目录执行：

```powershell
dotnet build PawnEditorUnofficialFix.csproj
```

项目会直接生成 `Assemblies\PawnEditorUnofficialFix.dll`。默认引用路径写在 csproj 里；如果你的安装路径不同，可以用 `-p:RimWorldDir=...`、`-p:WorkshopDir=...`、`-p:HarmonyDll=...` 或 `-p:PawnEditorDll=...` 覆盖。
