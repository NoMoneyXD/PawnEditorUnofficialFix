# Pawn Editor Unofficial Fix

由 DeepSeek-V4.1-Flash-1214 制作。

[Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) 的非官方 RimWorld 1.7 Harmony 修复补丁。

> 本补丁不是 Pawn Editor 的修改版本，且与 Pawn Editor 原作者无关，未获得其认可或担保。

[English](README.md)

## 简介

本补丁修复了 Pawn Editor 原本的各种 Bug。现在你可以正常保存 Pawn 的属性和偏爱颜色、修改 Pawn 的想法、在动物和机械体页面切换 Pawn 时看到正确的年龄、让无派系 Pawn 保持在 Humanlike 分类页面、阻止原版规则不允许的 Ideology 职位分配，以及加载 Pawn 后刷新编辑器页面。

需要注意的是，偏爱颜色必须是预设颜色。如果你调出来了非预设颜色，补丁会提醒你保存不了。

## 修复内容

- **Pawn 引用保存/加载**：Pawn Editor 的内联引用钩子只附加到 `Scribe_References.Look<ILoadReferenceable>()`，而 RimWorld 调用的是封闭实例化，例如 `Look<Faction>()`、`Look<Pawn>()` 和 `Look<Ideo>()`。在 RimWorld 1.7 的 Harmony 3 环境下，这些调用会绕过该钩子，因此派系、文化、政策、关系和社会想法会被保存为裸 LoadID，并在加载时变为 null 或随机对象。本补丁将 Pawn Editor 的现有逻辑附加到该开放泛型方法上，从而覆盖所有 `T : ILoadReferenceable`。
- **加载时文化确信度**：嵌套的 `Pawn_IdeoTracker` 实例会在顶层 Pawn 之前解析 `"__FACTIONIDEO"`，此时 Pawn Editor 的 `currentPawn` 为 null。原版随后会分配一个随机回退文化，并随机化认可度。本补丁会回退到当前正在加载的 Pawn。
- **Thought 删除**：Thought 行的删除按钮没有绑定到该行所属的组。点击任意行都会读取共享的静态 `NeedsCardUtility.thoughtGroup` 列表，而该列表在 `GetRows()` 之后只包含最后一个组。加载后，它还可能包含旧的 `Thought_Memory` 对象，从而产生 `Tried to remove memory thought ... but it's not here` 错误。现在每一行都会删除自己捕获的组。
- **加载后编辑器表格缓存过期**：`UITable` 只在目标的 `GetHashCode()` 发生变化时才会失效，但 Pawn Editor 会原地覆盖选中的 Pawn。本补丁会在文件加载后清除 Pawn Editor 的表格缓存，因此无需切换 Pawn，Thoughts 和其他标签页内容也会刷新。
- **动物和机械体的年龄显示**：动物和机械体的 Bio 页把年龄输入框显示的文字保存在标签页实例的 `ageBiologicalBuffer` 中，而这个实例在整个会话期间会被复用。切换 Pawn 时，数值虽然已经从新 Pawn 重新读取，但 `Widgets.TextFieldNumeric` 仍会优先显示非空的缓冲区，也就是上一个 Pawn 的年龄；只有 </> 按钮和 `SetAge` 会清空它，所以年龄要修改后才会变。本补丁会在该页为另一个 Pawn 绘制时清空旧缓冲区（同一个 Pawn 连续编辑时不清理，以免打断输入），并在加载文件后也重置一次。
- **动物和机械体的年龄下限**：负数年龄会被改回 0，并提示年龄不能为负，避免之后出现 `Tried to calculate period for negative ticks` 报错。
- **无派系分类**：Pawn Editor 的无派系列表只通过 `PawnEditor_PawnsFinder.GetHumanPawnsWithoutFaction()` 获取无派系 Pawn，且从不按分类过滤该列表，但 `CheckChangeTabGroup` 仍按 `selectedCategory` 选择 Animal/Mech 页签组。因此在选择 No Faction 后再切到 Animals 或 Mechs，会用动物和机械体的 Bio 页（年龄、性别、训练、羁绊）显示和编辑一个无派系 Human，保存和读取也会落到 Animal/Mech 的文件夹。本补丁在无派系时强制使用 Humans 分类、在左侧分类下拉框中禁用 Animals 与 Mechs 选项，并在选择 No Faction 时退出派系概览。
- **Ideology 职位与派系切换**：如果无派系 Pawn 已经持有 Ideology 职位（例如来自旧版本修复生效期间保存的文件），修改该 Pawn 的派系时，`Pawn.SetFaction` 会调用 `Precept_RoleSingle.Notify_MemberChangedFaction`，而原版代码直接访问 `oldFaction.IsPlayer`；旧派系为 null 时会抛出 `NullReferenceException`。异常会让 Pawn Editor 的派系切换回调在保存新派系和刷新页面之前中断，因此 Pawn 的派系虽然已经改变，编辑器却仍停在 No Faction，必须再选一次派系才会切换。本补丁在旧派系为 null 时跳过该通知（基类通知为空，解除职位的分支只适用于玩家派系），让 `SetFaction` 正常完成，编辑器也能切换到新派系。
- **无效的 Ideology 职位分配**：Pawn Editor 直接列出 `Ideo.cachedPossibleRoles` 中的全部职位，不检查 `Precept_Role.ValidatePawn`。因此给原版规则拒绝的 Pawn 选择职位时，`Precept_RoleSingle.Assign` 会记录 `Invalid pawn assigned to ... role`，却仍然写入职位；随后同一项校验又会在 `RecacheActivity` 或加载时把职位移除。本补丁包装 Pawn Editor 职位菜单项的动作，并直接复用原版 `Precept_Role.ValidatePawn`：校验不通过时，点击职位会显示原因并跳过本次分配。覆盖的情况包括无派系、死亡或已销毁、玩家派系中不是自由非奴隶殖民者，以及不满足职位要求的 Pawn。职位菜单和 `None` 选项仍然可用，符合原版规则的 Pawn 不受影响。
- **偏爱颜色保存**：Pawn Editor 的偏爱颜色回调把选中的颜色写入共享的 `ColorDef.color`，而不是改变 `pawn.story.favoriteColor` 所引用的 `ColorDef`。由于 `Pawn_StoryTracker` 只保存所引用 def 的名称，该编辑在重载/重启后会消失，并在本次会话剩余时间内影响其他使用该 def 的 Pawn。本补丁将匹配的 `ColorDef` 赋给 `pawn.story.favoriteColor`，而不修改共享 def；匹配通过游戏的 `IndistinguishableFrom` 比较进行（颜色冲突时优先 `Misc`/`Ideo`）。没有已加载 `ColorDef` 的自定义颜色会被拒绝并给出简短消息，从而保留之前的颜色。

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
- 日志前缀：`[Pawn Editor Unofficial Fix]`。启动时补丁会记录各项修复（FavoriteColor、Animal/Mech Age、No Faction 分类限制、Ideology 职位与派系切换、Ideology 职位分配拦截）是否安装成功。

## 构建

需要 .NET 10 SDK、RimWorld 1.7 的 `Assembly-CSharp.dll` 和 `UnityStubs.dll`、Harmony 3 的 `0Harmony.dll`，以及 Pawn Editor 1.7 的 `PawnEditor.dll`。
