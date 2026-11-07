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
- 曲线不是一种独立的 Slide，也没有“曲线模式”：先用普通折线 Slide 画出路径（可见节点），再用 SLIDE-Curve / SLIDE-Fit 在折线上添加曲线控制点；点击 Ongeki Check 时才会烘焙控制点，把折线变成实际的曲线台阶（可撤销）。场地变体同样可以添加控制点并被烘焙。
- 含曲线控制点的 Slide（Fit 除外）在烘焙前就可以绑定 CHIP / LONG：线的位置取自烘焙后的曲线（与编辑器预览、Ongeki Check 的烘焙结果相同），所以绑定的音符沿曲线显示、可以放置 / 擦除 / 镜像，烘焙后位置不变。EX 墙在曲线场地上按非曲线节点分段切换。Slide-Fit 烘焙时会被替换成两条新 Slide，仍不能绑定。
- 场地 Slide 可以缺少一侧的墙（右键菜单「缺少墙」：左墙 / 右墙，借用缺少颜色的 Red / Blue）：只画剩下的那面墙，没有黑色腹部，不参与场地重叠检查；墙上有 CHIP / LONG 或 EX 墙时不能去掉这面墙。OGKR / NYAGEKI 导入时，落单的墙导入为宽 1、缺少另一侧墙的场地 Slide。
- EX 墙（exside）的区间相对宿主起点保存，随宿主移动、粘贴。旧谱面（绝对 tick）读入时自动换算；已经留在墙外的区间由 Ongeki Check 的「清理失效的 EX 墙」裁剪 / 删除（可撤销）。EX 工具点击一段墙时：该段已全部是 EX 墙就挖掉，否则并入。

## HOLD 变体（N-key 段落）

工具栏 HOLD 旁的分裂按钮：HOLD-3key / 4key / 5key / 6key。变体 HOLD 在编辑器里带一层区分色，并在顶部标注 `Nkey`。

HOLD 的整段宽度 W 是墙到墙的距离，被均分为 WidthUnit 格，每格宽 u = W / WidthUnit（因此 W 必须是 WidthUnit 的倍数，且不超过 lane 总数）。两端的墙就是场地的左右边界。

| 变体 | 宽度 | 结构（从左到右） | 内部 Slide |
| --- | --- | --- | --- |
| 3key | 4, 8, 12, … | 墙 红 绿 蓝 墙 | 1 条（位置 1-3） |
| 4key | 6, 12, 18, … | 墙 红 绿 空 绿 蓝 墙 | 无（**检查时刻意不替换，保留 PATTERN**；红 1u、绿 2u / 4u、蓝 5u 由 PATTERN 直接提供） |
| 5key | 6, 12, 18, … | 墙 红 绿 紫 绿 蓝 墙 | 2 条（位置 1-3、3-5；位置 3 既是前一条的蓝终点，也是后一条的红起点） |
| 6key | 8, 16, 24, … | 墙 红 绿 蓝 空 红 绿 蓝 墙 | 2 条（位置 1-3、5-7） |

左/右边界由场地 Slide 自己绘制（粉/紫）。**红绿蓝线按普通 Slide 渲染**：一条普通 Slide 正好给出红（左边界）、绿（中心）、蓝（右边界）三条线，所以彩色线按 3 条一组切成若干条 Slide，方便整体拖动和调整。4key 的红 绿 空 绿 蓝 切不出等距的三线组，而且替换的目的是让段落的线变成 Slide、写谱时能和其他 Slide 合并，4key 不需要合并，所以检查时刻意不替换（也不提示），编辑器里仍显示场地预览，并直接画出红 1u、绿 2u（序号 0）、绿 4u（序号 1）、蓝 5u 四条线（u = W / 6），CHIP / LONG 可以直接绑在这些线和墙上。镜像物件时红 ↔ 蓝、绿 0 ↔ 绿 1。

创建变体 HOLD 时初始宽度取最小单位。点击 Ongeki Check 后，每个合法的变体 HOLD 被替换为：

- 一条覆盖该 HOLD 的场地 Slide（相同 lane、宽度和时间范围），左右边界由它绘制；
- 若干条普通 Slide，覆盖上表列出的彩色线位置，起点/终点与场地相同。

以下情况会保留原 HOLD 并给出 warning：宽度不是 WidthUnit 的倍数或超出 lane 范围、HOLD 上挂有 AIR / AIR-ACTION / AIR-SLIDE。

## Line 模型

`Ched.Core.Notes.Line`：一条竖直线，有中继点（`LineStep`），可以斜走。

- `StartTick`、`Position`（lane 坐标，可为小数）、`Steps`（相对起点的 `TickOffset` / `PositionOffset`）。
- `Kind`：`LeftSide`、`RightSide`、`Red`、`Green`、`Blue`、`Other`（`Other` 使用 `OtherColor`）。
- 随谱面一起保存；旧谱面没有 Line，读入后为空。

## 三分割线

24k 游戏区的第 8、16 条 lane 边界用更暗的分割线（与普通分割线同色同粗，即 `LaneBorderDarkColor`）重画，把场地三等分。

## BELL / FLICK

- **BELL** 复用 ExTAP（工具栏 / 命令名显示为 BELL），宽度固定为 1，画成圆角拉满的 ExTAP（ExTAP 同款渐变/描边/中间横线，形状为胶囊）。
- **FLICK** 复用 Flick，宽度固定为 8（**暂定**，见下），新增方向 `Direction`（Left / Right，默认 Left），画成指向该方向的箭头（左粉、右蓝）。工具栏 FLICK 是分裂按钮，下拉选择 ← / →。
- 两者都不绑定轨道（与 OngekiFumenEditor 一致：BEL / FLK 只有 XGrid 坐标），拖动只移动、不能改宽度。
- **BELL 的位置**：BELL 是“只有左边缘”的 ExTAP，`LaneIndex` 表示它的中心所在的 lane 边界。因此绘制、光标、拖动/擦除的判定都左偏 0.5 格，胶囊中心落在 `LaneIndex` 的边界线上；放置时吸附到最接近的 lane 边界（`floor(x / laneStep + 0.5)`）。FLICK 仍以点击位置为中心放置。
- 镜像时位置左右翻转，FLICK 方向同时互换。BELL 按它所在的 lane 边界镜像（边界 x → 24 − x）。

**与 OngekiFumenEditor 的对照**：OFE 里 FLICK / BELL 的大小是贴图像素（flick 104×69.333、bell 40×40，按 TextureSizeScale 缩放），不是 XGrid 宽度，所以 8 lane 只是占位，固定宽度集中在 `NoteView.FlickWidth` / `NoteView.BellWidth`。OFE 的网格是我们的 2 倍（其场地 ±24 XUnit = 48 单位，对应我们的 24 lane），今后导入/导出 OFE 时 X 要减半；OFE 的 `FlickDirection` 为 `Left = 1, Right = -1`，与这里的枚举值不同，转换时按名称对应。

## 按手上种类复制 / 粘贴 / 镜像

**复制与手上种类无关**，总是复制选区内的全部音符（含 LINE），绑定在被复制轨道上的 CHIP / LONG、被复制 Damage 上的子弹一并复制。剪切、粘贴、镜像粘贴、镜像选中音符**按“手上”（当前选中的音符工具）的种类执行**，不需要先开启任何开关：

| 手上 | 作用对象 | 镜像方式 |
| --- | --- | --- |
| 物件（被绑类）：CHIP / LONG / BULLET | CHIP、LONG、BULLET | 配置镜像：宿主不动 |
| 轨道：HOLD（含段落）/ SLIDE（含场地、激光）/ SLIDE-Curve / LINE / DAMAGE / BELL / FLICK | HOLD、SLIDE、LINE、DAMAGE、BELL、FLICK，以及绑定在这些轨道上的 CHIP / LONG、Damage 上的子弹 | 完整镜像：位置镜像 + 宿主上音符的配置镜像 |
| 其他（TAP、EX、SLA、CRUSH） | 按原版逻辑作用于选区内的全部音符（含 LINE） | 完整镜像 |

- **粘贴物件**：CHIP / LONG 粘回复制时所在的那条轨道本身（进程内记录），只做时间平移，必须保证同一条轨道还在谱面上且覆盖粘贴后的时间；子弹粘到粘贴后时间上的 Damage（有多个时优先横向覆盖原位置的那个），保持相对 Damage 左端的偏移。做不到的跳过并提示跳过数量；同一 Damage 同一位置已有子弹时不重复放置。复制来自其他进程时无法粘贴物件。
- **镜像物件 / 镜像粘贴物件**：CHIP / LONG 红↔蓝、左墙↔右墙换线，绿不变；同色线有多条时序号反转（5key / 6key 段落里最左的红 ↔ 最右的蓝），即几何镜像。宿主没有目标色的线（例如单独一条 Line）时保持原样。子弹在所在 Damage 内左右翻转。
- **粘贴轨道**：轨道组按几何位置粘贴，宿主在复制范围内的 CHIP / LONG、子弹随宿主一起出现（保留颜色、序号、相对时间 / 相对 Damage 的偏移）。宿主不在复制范围内的 CHIP / LONG / 子弹只能手持物件粘贴。
- **镜像轨道 / 镜像粘贴轨道（完整镜像）**：轨道组几何翻转，同时宿主上的音符做配置镜像，结果是整体的左右镜像：
  - SLIDE 的红线始终在左缘、蓝线始终在右缘，所以翻转时**缺色红↔蓝互换**（红绿↔绿蓝，红蓝、绿不变），绑在上面的 CHIP / LONG 红↔蓝换线。例：从右向左、缺红绿（只有蓝线）且蓝线上有蓝 LONG 的 SLIDE，镜像后是从左向右、缺绿蓝（只有红线）的 SLIDE 和红 LONG。
  - 场地 SLIDE / 段落 HOLD 的左右墙互换：墙上的 CHIP / LONG 左墙↔右墙，exside 区间也随墙换边；段落内同色多条线时序号反转。
  - DAMAGE 几何翻转，上面的子弹在 Damage 内左右翻转。
  - BELL / FLICK 左右镜像，FLICK 方向互换。LINE 只做几何镜像（种类不变，线上的 CHIP / LONG 不换线）。
- 剪切 = 复制全部 + 按手上种类删除；Delete 键删除范围内全部音符，不受手上种类影响。
- 镜像选中音符的默认快捷键为 **Ctrl+M**。右键菜单（编辑模式、手持该种类）的「(F) 镜像」做同样的事：被右键的音符在选区内时镜像选区内所有同类音符，否则只镜像这一个（BELL / FLICK / DAMAGE / BULLET / CHIP / LONG / LINE / HOLD / SLIDE；SLA 不支持）。

## 手持过滤（拖动）

**编辑**菜单 → “允许选择扩展轨道区域”下方的 **手持过滤** 开关（**默认关**，随设置保存）。它只作用于音符的**拖动/移动**，不影响复制/剪切/粘贴/镜像：

- 开启：只能拖动/移动与手上种类一致的音符。手上是物件时可移动 CHIP / LONG / BULLET；手上是轨道时可移动 HOLD / SLIDE / DAMAGE / BELL / FLICK；选区内另一类音符保持不动（拖动选区时子弹只随 Damage 移动）。
- 关闭：原版操作逻辑，任何音符都可以直接拖动，拖动选区时全部音符一起移动。
- 典型用途：想整体移动轨道时，避免误拖绑定在线上的 CHIP / LONG。

## 后续

- **FLICK 的宽度**：8 lane 为暂定值，需对照 OngekiFumenEditor 修正（注意其网格是我们的 2 倍）。
- **FLICK 改方向**：目前只能在放置前选方向，或对单个 FLICK 做镜像；还没有直接切换已放置 FLICK 方向的操作。
- **Line 的编辑界面**：Line 可以在工具栏手动创建，但尚无选择、移动、删除的 UI，也不参与属性窗口；复制总是包含 Line，剪切/粘贴/镜像在手上是轨道或原版逻辑时参与；N-key 段落本身已不再生成 Line。
- **绑定在 Line 上的物件**：Line 上放置并绑定其他物件尚未实现。
- **导出**：C2S / UGC 导出、新版纵条图（Marisa）导出目前都不识别 Line；场地 Slide 与 N-key 段落内部的普通 Slide 在 C2S 里都按普通 Slide 输出。纵条图不画 Slide 的中继点（只有起点与最后的终点）。
- **OngekiFumenEditor（.nyageki）**：导入 / 导出经由 OGKR 的对应关系。曲线控制点（OGKR 方言的 `#[CURVE]` / `LCO_CTRL`，.nyageki 的 `CurveControlPoint`）与 SLIDE-Curve 一一对应：节点中心 → 控制点中心 → 节点中心。一段有多个控制点时，导入在相邻控制点的中点（tick、位置各取中点）插入不可见节点，拆成多段；左右线控制点不对应（宽度变化等）的段按折线采样导入。导出时 Curve / Function（前后宽度相同）、Symmetry（前后节点对称）、Edge 写成控制点，其余按烘焙后的折线写出。彩色线（CLS）导入为 Line，曲线按折线采样。给游戏用的 OGKR 导出仍全部烘焙成折线。
- **变体 HOLD 的宽度限制**：调整变体 HOLD 宽度时尚未强制限制为 WidthUnit（3key 4 / 4key 6 / 5key 6 / 6key 8）的倍数，目前只在 Ongeki 检查时校验。
