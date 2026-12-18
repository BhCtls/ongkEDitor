# 图片转 Slide 插件实现记录

> **2026-12-13 更新：** 「图片转 Slide」已改为两个插件，共用同一个对话框 `ImageGridForm`：
> - 「图片/文字转彩色线」`Ched/Plugins/MiscTools/ImageToColorfulLinePlugin.cs`：输出 Colorful Slide（纯装饰线）。
>   描边模式沿黑格边界连线，按时间方向拆成单调段，一段一条彩色线，横边用 1 tick 斜线；竖线填充模式每列每段黑格一条竖线。位置取到半 lane。
> - 「图片/文字转子弹」`Ched/Plugins/BulletProcessing/ImageToBulletPlugin.cs`：一个黑格一颗子弹，每行一个 Damage。
>
> 下文描述的 Slide 路径算法（BuildPaths / CreateSlides / 辅助路径）已从代码中删除，需要时见此前的 git 历史。

本文记录 `ImageToSlidePlugin` 的设计思路、实现方法、测试样例构造方式，以及本轮自检查后修复的问题。

相关文件：

- `Ched/Plugins/MiscTools/ImageToSlidePlugin.cs`
- `Ched/Plugins/Core/ScorePluginArgs.cs`
- `Ched/UI/MainForm.cs`
- `Ched/Ched.csproj`

## 目标

插件目标是把上传图片转换成 Ched 谱面里的 Slide：

1. 读取图片并按阈值二值化。
2. 横向拟合为 8、12 或 16 份 lane。
3. 纵向不输入 tick 长度，而是固定每行 5 tick，由用户输入纵向行数，因此得到的是长方形格子。
4. 允许用户点击预览格子微调二值化结果。
5. 按二值化网格生成 Slide，并尽量让 Slide 在不跨越白色空洞的前提下占据更宽的可按区域。
6. 所有生成的 Slide 都从指定起始 tick 开始；界面默认起始 tick 使用当前光标 `currentTick`。

## 思考过程（可验证版）

核心问题可以看成把图片先降采样为一个布尔网格：

- 横轴是 lane，列数为 8、12 或 16。
- 纵轴是时间行，每行固定 5 tick。
- 黑格表示需要被 Slide 覆盖的区域。

一开始可以把每个黑格都当成一个很短的矩形 Slide 片段，再做合并。真正需要小心的是这些合并约束：

- 合并只应该发生在相邻时间行之间，不能因为中间空了一行就把 Slide 意外拉长。
- 三点水一类孤立点没有自然连通路径，需要从右侧或已有连通区域引入辅助路径，并在最后 5 tick 拐入目标点。
- 像“洗”字左下撇这种连续斜向笔画，如果相邻行的锚点移动距离可达，就应该用一条 Slide 连通。
- `Slide` 数量显示的是当前构造算法实际需要的条数，不宣称是数学意义上的“最少 Slide 数量”。后续宽度扩张只改善可玩性，不把某条 Slide 拉宽当成减少条数的证明。
- 最低宽度可以是 1。宽度大于黑色 run 时，为满足最低宽度可能会局部覆盖邻近白格；最低宽度为 1 时不会因为宽度要求额外跨格。

最新宽度策略是：每个黑色连续段只生成一个区间，由一条 Slide 覆盖整段宽度。这样不会因为最低宽度为 1 就把长度为 N 的 run 拆成 N 条重叠 Slide；白色空洞仍然作为分界，不把左右两个 run 合成一个。

路径中途结束而同一时刻仍有主路径继续时，结束路径不把当前位置当作可见终点，而是转入距离最近、历史较长的继续路径，再沿其后缀走到真实终点。多个 Slide 可以共享归路后的轨迹，但只有最终终点显示节点，避免横画中段出现终点音符和结束音效。

## 实现方法

### 插件入口

`ImageToSlidePlugin.Run` 负责：

- 从 `args.GetCurrentScore()` 取得当前谱面副本。
- 从 `args.GetSelectedRange()` 取得选区，用于默认横向范围和默认纵向行数。
- 从 `ScorePluginArgs.CurrentTick` 取得当前光标 tick，作为“起始 Tick”的默认值。
- 打开 `ImageToSlideForm`，让用户选择图片、阈值、反色、横向份数、纵向行数、最低宽度、起始 tick 和起始 lane。
- 用户确认后调用 `ImageToSlideConverter.CreateSlides`，把生成的 Slide 加入 `score.Notes.Slides` 并通过 `args.UpdateScore(score)` 写回。

为了不破坏 `IScorePluginArgs` 公共接口，`CurrentTick` 没有加到接口上，而是加到实际传入的 `ScorePluginArgs` 类中：

- `MainForm` 在执行插件时传入 `noteView.CurrentTick`。
- `ImageToSlidePlugin` 用 `args as ScorePluginArgs` 读取 `CurrentTick`。
- 如果将来外部插件宿主没有传 `ScorePluginArgs`，则回退到旧逻辑：使用选区起点。

### 图片二值化

`ImageToSlideConverter.Binarize` 的流程：

1. 把原图高质量缩放到 `columns x rows` 的小 Bitmap。
2. 对每个采样像素计算亮度：

   ```text
   luminance = 0.299R + 0.587G + 0.114B
   ```

3. `luminance <= threshold` 判定为黑格。
4. 如果启用反色，则把黑白结果取反。

这种做法让图片宽高和目标网格解耦，纵向行数完全由用户输入决定，时间长度固定为：

```text
总时长 = (行数 + 2) * 5 tick
```

额外的 2 行用于 Slide 从统一起点进入图案区域和辅助路径转向。

### 预览与微调

`BinaryImagePreview` 保存 `bool[,] cells`：

- `OnPaint` 按矩形格子绘制二值化结果。
- 鼠标左键点击某个格子时翻转该格布尔值。
- 触发 `CellsChanged` 后，表单更新黑格数、预计 Slide 数、辅助路径数和总时长。

### 行分段与宽度扩张

`BuildRowSegments` 对每一行做横向扫描：

1. 找出每个连续黑色 run。
2. 每个 run 只生成一个 segment。
3. run 宽度不小于最低宽度时，segment 直接覆盖整个 run：

   ```text
   expandedLane = runStart
   expandedWidth = runLength
   ```

4. run 比最低宽度窄时，在不越过 0 到 columns 边界的前提下向两侧补足最低宽度。
5. segment 另外保留原始黑色区间 `SourceLane/SourceWidth`，路径连通判断使用原始区间，避免最低宽度外扩误吞白色间隔。

这个策略的效果是：同一个黑色连续段只需要一条宽 Slide，手感更稳，也不会产生覆盖完全相同的冗余路径；两个黑色 run 中间有白格时不会互相扩张过去。

### 路径合并

`BuildPaths` 从时间起点向后处理。注意实现里时间第 0 行对应图片底部：

```csharp
int imageRow = rows - timeRow - 1;
```

每一行的 segment 会尝试接到上一时间行的路径上：

- 只考虑上一行刚结束的路径：

  ```text
  lastAssignment.Row == timeRow - 1
  ```

  这样空白行会打断路径，避免左侧 Slide 被意外拉长。

- `MatchSegments` 先按两个原始黑色区间的最短 lane 距离选择可达匹配，再用区间中心距离打破平局。
- 未匹配的新 segment 会生成新路径。
- 如果当前不是第 0 行，新路径会尝试从上一行仍在继续的 donor 路径分支；没有 donor 时从右侧支援位置进入。
- 当前 segment 的继承仍保持一对一贪心。没有继承到 segment 的结束路径，会从本行已经成功继续的路径里选择距离最近、历史较长的 `MergeTargetPath`。结束路径本身不复用，但输出时转入 `MergeTargetPath` 并沿其后缀到达统一终点。

### 孤立点与辅助路径

`BuildTimedPoints` 把路径 assignment 转为时间点：

- 如果路径从第 0 行开始，直接从目标 lane 开始。
- 如果路径中途才出现：
  - 有 donor：沿 donor 轨迹走到进入前 5 tick，再拐到目标。
  - 没有 donor：从右侧 `supportLane = columns - slideWidth` 进入，再在最后 5 tick 拐到目标。
- 如果同一条路径中间断行，也会在下一段开始前 5 tick 从上一位置拐到新位置。
- 如果路径在中途汇入另一条连通路径，则追加被汇入路径从汇合行开始的后缀；若后缀再次汇合，则继续追踪，直到连通分量的最终终点。

这就是“三点水”一类孤立点的处理方式：不是凭空在目标格出现，而是从右侧或已有连通路径拉一条 5 tick 支援节点。

### Slide 输出

`CreateSlides` 输出 Ched 的 `Slide`：

- 每条 `Slide.StartTick` 都设置为表单里的 `StartTick`。
- 表单 `StartTick` 默认来自 `noteView.CurrentTick`，用户仍可在数字框中手动改。
- 每条 Slide 使用 `CenterlineColorName = "Transparent"`。
- 起点用整幅拟合宽度作为技术锚点，后续 `StepTap` 使用 `LaneIndexOffset` 和 `WidthChange` 表达实际图案位置与扩张宽度。
- 每个路径末尾节点设为可见，前面的辅助节点默认隐藏。
- 汇合路径共享同一个最终可见节点，中途汇合点保持隐藏。

因此，“在 currentTick 生成”的实际含义是：所有生成对象的 `Slide.StartTick` 等于当前光标 tick；图案本体和辅助转向点通过后续 `TickOffset` 展开。

## 测试样例构造

测试不需要依赖真实图片，优先直接构造 `bool[,] cells`，这样能精确覆盖边界情况。真实图片只用于 UI 和二值化抽样的人工验收。

### 1. 连续黑色 run 扩张

构造 1 行 16 列：

```text
0000111100000000
```

最低宽度为 1 或 2 时，都应只生成 1 个 segment 和 1 条 Slide，并覆盖 lane 4、width 4。

检查点：

- `BuildPaths(cells, 1).Count == 1`
- `BuildPaths(cells, 2).Count == 1`
- assignment 的 `Lane == 4`
- assignment 的 `Width == 4`

### 2. 白色空洞不能被跨越

构造：

```text
0011001100000000
```

最低宽度为 1 或 2 时，应识别出两个独立 run：

- 第一个 run：lane 2、width 2
- 第二个 run：lane 6、width 2

检查点：

- 没有 assignment 的覆盖区间从 lane 2 延伸到 lane 8。
- 两个 run 分别扩张，互不合并。

### 3. 相邻行垂直连通

构造 3 行，所有行同一位置为黑：

```text
0001000000000000
0001000000000000
0001000000000000
```

最低宽度为 1，应合并为一条路径，包含 3 个连续 assignment。

检查点：

- `BuildPaths(cells, 1).Count == 1`
- assignment 行号连续：0、1、2
- 输出 Slide 数为 1

### 4. 空白行打断路径

构造：

```text
0001000000000000
0000000000000000
0001000000000000
```

最低宽度为 1 时，中间空白行必须打断路径，不能把上下两个点强行当成连续路径。

检查点：

- 至少生成两段路径，或后一段带辅助路径。
- `UsesAuxiliary == true` 的路径数量大于 0。
- 不存在跨过空白行仍连续增长的单条路径。

### 5. 孤立点从右侧支援

构造一个只在第 3 个时间行出现的孤立点，前面没有任何 donor：

```text
0000000000000000
0000000000000000
0000010000000000
0000000000000000
```

检查点：

- 路径 `UsesAuxiliary == true`。
- 第一个支援点在右侧 `columns - slideWidth`。
- 进入目标点前存在一个 `firstTick - 5` 的转向点。
- 目标点在 `firstTick` 到达。

### 6. 三点水

构造 3 个互不相邻的小点，例如：

```text
0000001000000000
0000000001000000
0000010000000000
```

检查点：

- 每个孤立点都生成路径。
- 无 donor 时从右侧支援。
- 有 donor 候选时选择锚点最近的 donor。
- 每条辅助路径都在最后 5 tick 拐入目标。

### 7. “洗”字左下撇

构造一个斜向连续笔画：

```text
0001000000000000
0010000000000000
0100000000000000
1000000000000000
```

最低宽度为 1 或 2 时，只要相邻行锚点移动距离不超过允许值，就应该合并为较少路径，形成一条可连通的斜向 Slide。

检查点：

- 相邻行可达时复用同一 `ImageSlidePath`。
- 输出点的 tick 单调递增。
- lane 按预期逐行移动。

### 8. 边界 lane

构造贴左和贴右的 run：

```text
1100000000000011
```

检查点：

- `Lane >= 0`
- `Lane + Width <= columns`
- `slideWidth == columns` 时不会越界。
- `slideWidth == 1` 时左右边界仍能生成。

### 9. currentTick 起点

直接调用：

```csharp
var slides = ImageToSlideConverter.CreateSlides(cells, 1234, 0, 1);
```

检查点：

- 所有 `slide.StartTick == 1234`。

插件入口的集成检查：

- `MainForm` 执行插件时构造 `new ScorePluginArgs(..., noteView.CurrentTick, updateScore)`。
- `ImageToSlidePlugin.Run` 默认把 `ScorePluginArgs.CurrentTick` 放进起始 Tick 数字框。
- 若用户打开窗口后手动改起始 Tick，则按用户输入生成。

### 10. 随机不变量测试

随机生成：

- columns 从 8、12、16 中取。
- rows 在 1 到 128 之间取。
- 最低宽度在 1 到 columns 之间取。
- 每个格子按 0.1 到 0.6 的概率随机为黑。

对每组调用 `BuildPaths` 和 `CreateSlides`，检查：

- 不抛异常。
- 所有 Slide 的 `StartTick` 都等于传入起点。
- 所有 Step 的 tick offset 单调不减，最好严格递增；同 tick 覆盖由 `AddPoint` 替换处理。
- 所有 lane、width 都在 0 到 columns 范围内。
- `Width >= slideWidth`，除非后续改为允许更细的特殊输出。
- 每条 Slide 至少有一个终点可见。
- 当 run 长度大于等于最低宽度时，扩张不能跨出该 run。

### 11. 分叉后汇合的终点

按时间方向构造：

```text
00111100
00100100
00111100
```

第一行是宽段，第二行分成两支，第三行再次汇合。最低宽度为 1 时应生成 2 条 Slide；其中一条在汇合时成为另一条的后缀跟随者。

检查点：

- `BuildPaths(cells, 1).Count == 2`
- 恰有一条路径具有 `MergeTargetPath`
- 两条输出 Slide 的最后一个 StepTap 具有相同的 tick、lane 和 width
- 汇合行的节点不是跟随路径的可见终点

### 12. 孤立小锚点归入主路

按时间方向构造：

```text
10000000
10010000
10000000
```

中间行 lane 3 是孤立小锚点，lane 0 的主路持续到最后一行。小锚点路径结束时即使与主路的 lane 距离大于最低宽度，也应转入仍在继续的主路。

检查点：

- 仍然生成 2 条路径，不修改原有分段结果
- 小锚点路径具有指向主路的 `MergeTargetPath`
- 两条 Slide 的最后一个可见 StepTap 具有相同的 tick、lane 和 width
- 小锚点所在位置没有可见终点，因此不会在文字描绘中途触发 Slide 结束音效

## 自检查与修复记录

已经修复的问题：

- 起始 tick 旧逻辑来自选区起点，没有选区时容易落到 0。现在 `MainForm` 把 `noteView.CurrentTick` 注入 `ScorePluginArgs`，图片转 Slide 默认在 currentTick 生成。
- 纵向拟合不再输入最低 tick，而是固定 `FittingTick = 5`，用户输入行数。
- 最低宽度允许为 1。
- `Slide 宽度` 语义调整为 `最低宽度`，同一黑色连续 run 内的 Slide 会尽量扩张到整段宽度。
- 连续 run 改为一段一条 Slide，不再按 `ceil(runLength / slideWidth)` 拆出重叠锚点。
- 路径合并只允许连接上一时间行，空白行会打断路径，避免左侧 Slide 被意外拉长。
- 未连通区域会从 donor 或右侧支援路径进入，并用最后 5 tick 转向目标。
- 路径汇合后会沿存活路径走到真实终点，防止可见终点节点落在横画中段。
- 中途结束的孤立小锚点会归入最近的继续主路，不再自行发出结束音效。
- 预览格支持点击单格翻转，便于手动微调。
- 生成前检查空结果、结束 tick 溢出；Slide 数超过 1000 时弹出确认。

仍需注意的点：

- 当前 `paths.Count` 是构造算法实际生成条数，不是严格数学最小值。
- 当最低宽度大于黑色 run 长度时，为满足最低宽度可能会覆盖邻近白格；如果要求绝不碰白格，应把最低宽度设为 1，或另行增加“禁止外扩”的模式。
- 本轮直接运行 `msbuild` 时当前 PowerShell 环境没有 `msbuild` 命令。重跑完整构建可使用 Visual Studio Developer Command Prompt，或使用本机实际 `MSBuild.exe` 完整路径执行：

  ```powershell
  MSBuild.exe Ched.sln /p:Configuration=Release /p:Platform=x86
  ```

## 手工验收流程

1. 打开 Ched，移动光标到一个非 0 tick。
2. 运行“图片转 Slide”插件。
3. 确认“起始 Tick”默认值等于当前光标 tick。
4. 选择一个黑白图片，切换 8、12、16 份观察预览。
5. 调整阈值和反色，点击若干格子微调。
6. 分别用最低宽度 1、2、4 生成，检查：
   - 所有 Slide 的起始 tick 都在当前光标位置。
   - 连续黑色区域变宽，容易按住。
   - 白色空洞没有被两个 run 的扩张吞掉。
   - 三点水等孤立点有辅助 Slide 进入。
   - 斜向笔画尽量用连续 Slide 连接。
