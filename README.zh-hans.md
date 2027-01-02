# Pawn Editor Unofficial Fix

由 DeepSeek-V4.1-Flash-1214 制作。

[Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) 的非官方 RimWorld 1.7 Harmony 修复补丁。

> 本补丁不是 Pawn Editor 的修改版本，且与 Pawn Editor 原作者无关，未获得其认可或担保。

[English](README.md) | [详细修复索引](FIXED.md)

## 修复内容

### 保存与加载

- **Pawn 引用**：Pawn Editor 保存的派系、文化、政策、关系和社交想法现在会作为真实对象加载，不再成为裸 LoadID 或空引用。
- **文化确定性**：通过 Pawn Editor 加载的 Pawn 会保留所属派系的文化与确定性，不再被随机回退文化并重置确定性。
- **偏好颜色**：偏好颜色的修改会在 Pawn Editor 文件和正常殖民地存档中保留。可以选择任意 RGBA 颜色，不再修改共享的 `ColorDef`；1.7.0 写入的自定义颜色仍然可以读取。

### 编辑器界面与列表

- **Thought 删除**：每一行的删除按钮只删除该行自己的想法组。
- **Trait 删除**：删除操作会等左侧面板绘制结束后再执行，不再中断窗口绘制。
- **重新打开编辑器**：再次打开时，Gear、Equipment & Scattered Loot、Animal/Mech、Settlements 等表格会显示当前内容。
- **就地修改**：执行修改后，表格行会刷新。
- **加载文件**：加载 Pawn 或 Colony 时，会等整个加载完成后再刷新物品快照、左侧 Pawn 列表、派系概览、想法、装备和动物/机械体年龄栏。
- **Pawn 列表**：当商队成员同时也是世界 Pawn 时，Colony、Caravan 和 World 分组仍保持对齐。
- **动物/机械体年龄**：切换 Pawn 后，年龄栏显示当前 Pawn 的年龄，而不是上一个 Pawn 留在输入缓冲中的值。
- **负年龄**：小于 0 的年龄会被设为 0，并显示提示。
- **无派系分类**：保持选择 Human 分类，同时禁用 Animals 和 Mechs 分类选项。
- **无派系与无派系机械体**：存档中存在无派系（且没有名字）的机械体时，选择无派系不再每帧抛出 `NullReferenceException`。无派系列表现在只包含有名字的 Humanlike Pawn。
- **生命值图标**：没有状态图标的 Hediff 不再向 `GUI.DrawTexture` 传入空贴图，也不会再因此刷满 `null texture passed to GUI.DrawTexture` 警告。
- **DevButton**：编辑器已打开时，点击调试工具栏按钮只会关闭编辑器，不会再立刻重新打开。

### 删除与清理

- **Items 标签页**：删除物品后会把它从列表移除，不再记录虚假的 “Thing was not found” 错误。
- **重复的 Discard 警告**：删除 Gear 和 Equipment/Loot 中的物品时，不会对已经丢弃的物品再次调用 Discard 并记录警告。
- **删除 Pawn**：现在可以正确删除地图上、已 despawn/位于世界或容器中的 Pawn；派系页面会刷新，删除死亡 Pawn 时还会清理留下的空尸体，避免持续报错。
- **删除确认**：删除时不会再移除无关的 Pawn、从确认回调中抛出异常，或在勾选“不再询问”后留下没有关闭的确认框。
- **损坏的关系**：删除关系只有单边记录或对侧关系跟踪器缺失的 Pawn 时，不再抛出 `NullReferenceException`。

### Ideology 职位

- **改变派系**：持有 Ideology 职位的无派系 Pawn 可以正常改变派系，不会因 `NullReferenceException` 让编辑器卡在 No Faction。
- **无效职位分配**：Pawn Editor 会复用原版职位校验，显示 Pawn 不能担任该职位的原因并跳过分配，不再记录无效职位错误。

### 复制与粘贴

- **装备剪贴板**：Copy/Paste 现在会恢复物品栏内容，跳过把 Pawn 粘贴到自身，并刷新 Animal/Mech 的动物表格。Pawn Editor 的剪贴板只包含衣物、装备和物品栏，不包含特质、基因或技能。

每项修复首次出现的版本、当前源码文件、补丁安装入口和 Harmony 目标方法，见 [FIXED.md](FIXED.md)。

## 依赖与加载顺序

- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)（`brrainz.harmony`）
- 游戏本体和 DLC
- [Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790)（`ISOREX.PawnEditor`）
- **Pawn Editor Unofficial Fix**

请把本 Mod 排在 Pawn Editor 下方。

## 安装

将压缩包中的 `PawnEditorUnofficialFix` 文件夹解压到 `RimWorld/Mods/`，启用后排在 Pawn Editor 下方。

## 说明

- 本 Mod 没有设置项，也不添加任何内容。
- 现有的 Pawn Editor 1.6 内联 XML 文件仍然兼容。
- 在 1.7 引用 bug 生效期间保存的 Pawn 文件只包含 LoadID，缺少被引用对象的数据。应用本补丁后，需要重新保存这些 Pawn。
- 用旧版 Pawn Editor 或更早版本的本补丁修改过的“偏好颜色”从未写入新颜色，存档里仍然是原来的颜色定义。更新到 1.3.0 后，请重新选择一次想要的颜色并保存该 Pawn。
- 自定义偏好颜色以 RGBA 文本保存在 `ColorDef` 引用中。读取这种颜色需要本补丁；没有本补丁时，RimWorld 会记录找不到 `ColorDef`，偏好颜色会变为空。预设颜色仍使用正常的 def 名称。
- 启动时会以 `[Pawn Editor Unofficial Fix]` 为前缀记录各项可选修复是否安装成功。

## 构建

需要 .NET 10 SDK、游戏根目录中 RimWorld 1.7 的 `Assembly-CSharp.dll` 和 `UnityStubs.dll`、Harmony 3 的 `0Harmony.dll`，以及 Pawn Editor 1.7 的 `PawnEditor.dll`。

在仓库根目录执行：

```powershell
dotnet build PawnEditorUnofficialFix.csproj
```

项目会直接生成 `Assemblies\PawnEditorUnofficialFix.dll`。默认引用路径写在 csproj 中；如果你的安装位置不同，可以用 `-p:RimWorldDir=...`、`-p:WorkshopDir=...`、`-p:HarmonyDll=...` 或 `-p:PawnEditorDll=...` 覆盖。
