# Ongeki 检查、场地与段落

工具栏的 **Ongeki Check**（原 C2S Check，快捷键命令 ID 不变）会依次做：

1. 把变体 HOLD（N-key 段落）替换为场地 Slide + 内部普通 Slide（可撤销）；
2. 原有的 C2S 检查（曲线烘焙、AirSlide 绑定修复、去重、ExHold 检测、宽度检查）；
3. 场地重叠 warning。

## 场地

- 场地是 `Slide.Variant = PinkPurpleField` 的 Slide：左边界粉色、右边界紫色、腹部黑色，在最底层渲染（先于车道线和其他音符）。
- 背景（场地内外）均为灰色，只有场地覆盖的区域是黑色。
- 同一时间内只能有一个场地。时间区间相交（只首尾相接不算）时，Ongeki 检查会给出 `Warning: 场地重叠`，不阻止检查通过。
- 普通 Slide 为红（左边界）、绿（中线）、蓝（右边界）三条线。在场地内画普通 Slide 不会再给场地加中继点：中继点只会加到与当前绘制模式同一变体的 Slide 上。
- SLIDE-Curve / SLIDE-Fit 与变体可以组合：切换到曲线模式不会丢失当前变体，选择变体也不会丢失曲线模式；此时曲线中继点直接加到同变体的 Slide 上。

## HOLD 变体（N-key 段落）

工具栏 HOLD 旁的分裂按钮：HOLD-3key / 4key / 5key / 6key。变体 HOLD 在编辑器里带一层区分色，并在顶部标注 `Nkey`。

HOLD 的整段宽度 W 被均分为 K+1 份，每份宽 u = W / (K+1)，在 lane 边界 0, u, 2u, …, W 上依次是：**左边界、K 条彩色线、右边界**。因此 **W 必须是 K+1 的倍数**。例如 3key、W=4：位置 0 1 2 3 4 对应 左 红 绿 蓝 右。

左/右边界由场地 Slide 自己绘制（粉/紫）。**红绿蓝线按普通 Slide 渲染**：一条普通 Slide 正好给出红（左边界）、绿（中心）、蓝（右边界）三条线，所以 K 条彩色线按 3 条一组切成若干条 Slide，方便整体拖动和调整。只有 4key（红 绿 绿 蓝）无法按三条线切分，仍然使用 Line。

| 变体 | 宽度 | 各位置（从左到右） |
| --- | --- | --- |
| 3key | 4, 8, 12, … | 左 红 绿 蓝 右（红绿蓝 = 1 条 Slide，位置 1-3） |
| 4key | 5, 10, 15, … | 左 红（Line） 绿（Line） 绿（Line） 蓝（Line） 右（**暂不可用**） |
| 5key | 6, 12, 18, … | 左 红 绿 蓝/红 绿 蓝 右（2 条 Slide：位置 1-3、3-5；位置 3 既是前一条的蓝终点，也是后一条的红起点） |
| 6key | 7, 14, 21, … | 左 红 绿 蓝 红 绿 蓝 右（2 条 Slide：位置 1-3、4-6） |

创建变体 HOLD 时初始宽度取最小单位（K+1）。点击 Ongeki Check 后，每个合法的变体 HOLD 被替换为：

- 一条覆盖该 HOLD 的场地 Slide（相同 lane、宽度和时间范围），左右边界由它绘制；
- 若干条普通 Slide，覆盖上表列出的彩色线位置，起点/终点与场地相同。

以下情况会保留原 HOLD 并给出 warning：4key（暂不可用）、宽度不是 K+1 的倍数、HOLD 上挂有 AIR / AIR-ACTION / AIR-SLIDE。

## Line 模型

`Ched.Core.Notes.Line`：一条竖直线，有中继点（`LineStep`），可以斜走。

- `StartTick`、`Position`（lane 坐标，可为小数）、`Steps`（相对起点的 `TickOffset` / `PositionOffset`）。
- `Kind`：`LeftSide`、`RightSide`、`Red`、`Green`、`Blue`、`Other`（`Other` 使用 `OtherColor`）。
- 随谱面一起保存；旧谱面没有 Line，读入后为空。

## 后续

- **4key 段落**：暂不可用（红 绿 绿 蓝）。目前点击会提示不可用，已有的 4key HOLD 在检查时保留原样。
- **Line 的编辑界面**：Line 可以在工具栏手动创建，但尚无选择、移动、删除的 UI，也不参与复制/剪切/粘贴和属性窗口；N-key 段落本身已不再生成 Line。
- **绑定在 Line 上的物件**：Line 上放置并绑定其他物件尚未实现。
- **导出**：C2S / UGC 导出、新版纵条图（Marisa）导出目前都不识别 Line；场地 Slide 与 N-key 段落内部的普通 Slide 在 C2S 里都按普通 Slide 输出。
- **变体 HOLD 的宽度限制**：调整变体 HOLD 宽度时尚未强制限制为 K+1 的倍数，目前只在 Ongeki 检查时校验。
