# ver2迎来大变：右键展开详细属性

## Context

1. **右键属性菜单**：现在修改 note 属性只能框选后打开 Note Property Manager（整谱克隆、表格编辑）。用户希望在**橡皮擦模式**下，手上持有某种 note 工具时，右键一个同类 note 直接弹出级联菜单（样式同“插入 ▶ 插入模板 ▶”），点选即改属性。（目的是先只在橡皮擦模式试用，之后再决定封存或扩大到其它模式。）
   - 已确认的规则：
     - 菜单形式参照 UMIGURI 的右键菜单：在光标处弹出，没有标题项，末尾是 Cancel。属性较多，所以一级菜单只放属性，二级菜单才放枚举候选值或数值。
     - “同类”只按工具按钮严格区分：HOLD 与 3/4/5/6key 各自独立；SLIDE（含 Curve/Step）、SLIDE-Field、BEAM 各自独立。BULLET 样式、FLICK 方向、LINE 种类、BELL Type 本身就是菜单要改的属性，不参与匹配。
     - 作用范围：被右键的 note 在当前选区内时，修改选区内所有同类 note；没有选区或 note 不在选区内时，只改这一个。
2. **网络接口内容调整**：页面仍写着“Ched 网络接口 / umiguri / 在 ched 撤销”。更严重的是 GET/PUT 不覆盖 Ongeki 新增的音符：
   - GET 不返回 LINE。
   - PUT 不删除也不插入 LINE/CHIP/LONG。替换 Slide/HOLD 时，绑在上面的 CHIP/LONG 会被 stash 掉，新的不会插回，等于静默丢失。
   - 选区内、但所属 Damage 不在选区的 BULLET 会被删掉且无法插回。
   - 校验不检查 Bullets/Lines/LineChips/LineLongs。
   - 模板（同一 JSON 格式）插入时也不处理 LINE/CHIP/LONG。

用户自行编译，错误会回馈到ai。

---

## 1. 右键属性菜单（只在 EditMode.Erase）

### 新文件
- **`Ched/UI/NoteView.PropertyMenu.cs`**：`partial class NoteView`，放全部菜单逻辑。
- **`Ched/UI/Operations/NotePropertyOperations.cs`**：通用属性修改操作：
  ```csharp
  /// 音符单个属性的修改（右键属性菜单）。
  public class ChangeNotePropertyOperation<T> : IOperation
  {
      // ctor(string description, T before, T after, Action<T> setter)
      public void Redo() { setter(after); }
      public void Undo() { setter(before); }
  }
  ```
- **`Ched/Ched.csproj`**：加两个 `<Compile Include>`。PropertyMenu 用 `<DependentUpon>NoteView.cs</DependentUpon>`，SubType 与 NoteView.cs 一致，写法参照 `MainForm.Menu.cs` 的条目。

### 触发
在 partial 中 `override OnMouseUp`：先调 `base.OnMouseUp(e)`（Rx 的 mouseUp 依赖它），再判断 `e.Button == Right && Editable && EditMode == EditMode.Erase`。满足时把坐标转成谱面坐标，写法同其它处理器：`GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(e.Location)`。然后命中测试。命中同类 note 就 `new ContextMenuStrip().Show(this, e.Location)`，没命中则什么都不做。橡皮擦左键逻辑不变。

### 命中测试（只测手上那一类，避免被别的类型挡住）
`object HitTestHeldNote(PointF scorePos)` 按 `NewNoteType` 分派，复用现有工具：

| 手上 | 匹配条件 | 命中方式（现有代码） |
|---|---|---|
| ExTap (BELL) | `Notes.ExTaps` | `GetClickableRectFromNotePosition(note)`（带半格偏移的重载） |
| Flick | `Notes.Flicks` | `GetClickableRectFromNotePosition(tick, lane, width)` |
| Damage | `EditableDamages` | 同上 |
| Bullet | — | `HitTestBullet(scorePos)` |
| SlaNote | `Notes.Slas` | 起点/终点矩形（同擦除处理器 L2411） |
| LineChip / LineLong | `Notes.LineChips` / `LineLongs` | `TryGetLineBoundRect`（同擦除处理器 L2292-2309） |
| Line | `TryFindLineAt(...)` 后取 `Host is Line` | 现有 1.5 lane 最近线查找 |
| Hold | `hold.Variant == NewHoldVariant` | 起点/终点矩形 |
| Slide / SlideCurve | `slide.Variant == NewSlideVariant` | 起点、可见节点（`!IsHiddenJoint`）矩形，再测本体 `NoteGraphics.GetSlideBackgroundPath(...).PathPoints.ContainsPoint`（同 L2124-2135） |

Tap、SLIDE-Field、Crush、ExTool 没有可编辑属性，不弹菜单。

### 作用范围
`List<T> ResolveTargets(note)`：
- 当选区非空，且 note 在 `GetSelectedNotes()` 内（Line 用 `GetSelectedLines()`）时，返回选区里所有满足同一匹配条件的 note。
- 否则返回 `[note]`。

### 菜单结构（参照 UMIGURI 右键菜单，无标题项）
```
一级（属性）                二级（候选值 / 数值）
(T) Type          ▶        ✓ (0) Up
(D) 方向          ▶          (1) Down
(S) 样式          ▶          ...
(P) Speed         ▶        ✓ 1.0          ← 当前值（目标值不同时显示“(混合)”）
                             (I) 输入…
──────────
Cancel
```
- **一级菜单**：只放该类型的属性，每项都有二级菜单。用 `(&X)` 助记键，按键即可展开。没有标题项。末尾是分隔线 + `Cancel`（关闭菜单，Esc 同效）。
- **二级菜单：枚举属性**列出全部候选值，助记键按 `(0)…(9)(A)…` 编号（同截图）。所有目标的值相同时勾选该值。有颜色的属性（LINE 种类、SLIDE 缺少颜色）在项前画色块，BULLET 样式画子弹图标（`g.DrawBullet`，画法同 `MainForm.CreateBulletIcon`）。不可选的值置灰。
- **二级菜单：数值属性**有两项。第一项是勾选状态、只用于显示的当前值；第二项 `(I) 输入…` 弹框，用 `EditorDialogUi.TryPromptText`（同程序集 internal，`using Ched.Plugins;`），数字解析同 `NotePropertyForm.TryParseNumber`（Invariant 后 Current）。
- 选区批量修改时菜单外观不变，靠“目标值不同则不勾选 / 显示(混合)”体现多选。

### 菜单内容（字段与 `NotePropertyForm` 对齐，另加 FLICK / LINE / CHIP·LONG / HOLD 段落）

| 类型 | 菜单项 |
|---|---|
| BELL | Type ▶ `ExTapType` 8 值 |
| FLICK | 方向 ▶ Left / Right |
| DAMAGE | Shooter ▶、Target ▶、Size ▶、PlaceOffset ▶ 输入…、RandomOffset ▶ 输入… |
| BULLET | 样式 ▶ `BulletVariants.All`（`DisplayName`）、Speed ▶ 输入…、Offset ▶ 输入…（clamp 0..Damage.Width） |
| SLIDE（普通） | 缺少颜色 ▶ `SlideMissingColors.All`（`DisplayName`）。会让带 CHIP/LONG 的线消失的候选值置灰（`SlideMissingColors.Lacks` + `Notes.GetBoundNotes(slide)`） |
| BEAM | ShootOffset ▶ 输入… |
| HOLD / Nkey | 段落 ▶ HOLD / 3key / 4key / 5key / 6key。以下候选值置灰：任一目标 `!HoldVariants.IsValidWidth(v, width)`；或目标上有 CHIP/LONG 且 key 数会变化（避免脱绑） |
| LINE | 种类 ▶ LeftSide / RightSide / Red / Green / Blue / Other(自定义颜色…，`ColorDialog`)。绑在该 Line 上的 CHIP/LONG 一并改绑：`note.Bind(line, newKind, note.Ordinal)`，用 `ChangeLineBoundNoteOperation(note, before, after)` 记录 |
| CHIP / LONG | EX化 ▶ 开 / 关 |
| SLA | Channel ▶ Ch0..Ch9, ChA..ChE（显示名同 `NotePropertyForm.GetSlaChannelDisplayName`） |

### 撤销
每次点选 = 一个 `CompositeOperation`，描述如“修改 BULLET 样式”，用 `OperationManager.InvokeAndPush` 提交。只收录值实际变化的目标，没有变化就不入栈。
- 普通属性：`ChangeNotePropertyOperation<T>`。
- BULLET：沿用 `ChangeBulletOperation` + `CaptureState()`（Speed/Offset 的 clamp 在 setter 里，状态快照能记录 clamp 后的值）。

刷新靠已有的 `OperationHistoryChanged → NoteView.Invalidate()`。

不做“打开 Note Property Manager…”入口：它以选区为输入，单个 note 场景用不上。

---

## 2. 网络接口调整

### `Ched/UI/NoteView.cs`
- 新增 `public Core.NoteCollection GetSelectedNotesForApi()`：
  1. `GetSelectedNotes()` 加上 `GetSelectedLines()`，再 `AddRiders(notes)`。
  2. 去掉宿主不在集合内的 CHIP/LONG 和 Damage 不在集合内的 BULLET（同 `CopySelectedNotes` L3754-3758 的规则）。

  这样 GET 返回的集合与 PUT 替换掉的集合完全一致，不再出现“删了插不回”。
- `ReplaceSelectedNotes`：
  - `selected` 改用 `GetSelectedNotesForApi()`。
  - 删除顺序：Bullets → LineChips → LineLongs → 短音符 → Holds/Slides/Lines/Crushes/Slas。先删绑定音符，宿主删除时 stash 为空，撤销能对称恢复。
  - 插入顺序：宿主（含 `InsertLineOperation`）→ LineChips/LineLongs → Damages 之后的 Bullets。
  - 插入前 `replacement.RemoveOrphanBullets()` 和 `replacement.RemoveOrphanLineNotes()`。
  - 撤销描述改为“通过网络接口替换选中音符”（保持不变即可）。
- `InsertFragmentAtCurrent`（模板，同一格式）：
  - origin/offset 计入 `Lines`（StartTick，`Math.Max(0, …)`）。
  - 插入 Lines/LineChips/LineLongs（绑定音符 tick 相对宿主，自动跟随），并 `RemoveOrphanLineNotes()`。
  - `ComputeFragmentLastTick` 计入 Lines。

### `Ched/UI/MainForm.cs`
`GetSelectionApiModel()` 改用 `NoteView.GetSelectedNotesForApi()`。

### `Ched/UI/MainForm.Menu.cs`
`AddTemplate`：
- 改用 `GetSelectedNotesForApi()`。
- 空判断补上 Lines/LineChips/LineLongs/Bullets。

### `Ched/Networking/SelectionApiModel.cs`
- `ApiVersion` 默认改为 2，`Validate` 接受 1 或 2。
- 抽出共用的 `ValidateNotes(NoteCollection)`，供 `Validate` 与 `ValidateFragment` 共用，去掉两份重复代码。新增检查：
  - HOLD 段落宽度：`HoldVariants.IsValidWidth`。
  - BULLET：`Damage` 非空且在集合的 Damages 内；Speed 0..10。
  - LINE：StartTick ≥ 0，所有点的 Position 在 `LaneMin..LaneMaxExclusive` 内。
  - CHIP/LONG：Host 非空且在集合的 Slides/Holds/Lines 内；LONG 的 `EndTick ≥ StartTick`。

### `Ched/Networking/LocalNoteApiServer.cs`
- 令牌头改为 `X-onEDitor-Token`，同时兼容旧的 `X-Ched-Token`。
- `CreatePage()` 重写：
  - 标题/h1 用 `Program.ApplicationName + " 网络接口"`。
  - 说明改为 Ongeki 用途：读取/替换选区音符，用于脚本、批处理、交给 LLM 处理或调试；应用后可在编辑器里撤销。去掉 umiguri。
  - 保留“刷新 / 应用 JSON”。
  - 新增简短参考区：
    - 接口：`GET /api/selection`、`PUT /api/selection`、令牌头、409 = 选区已变化需先刷新。
    - `notes` 各集合：taps, exTaps(BELL), flicks, damages, bullets(绑 damage), holds(variant 0/3/4/5/6), slides(variant 0 普通/1 场地/2 激光, missingColor, beamShootOffset), lines(kind 0-5), lineChips/lineLongs(绑宿主, isEx), slas, crushes。
    - lane 坐标与 ticksPerBeat 的含义。

---

## 关键复用
- 命中测试：`GetClickableRectFromNotePosition`（两个重载）、`HitTestBullet`、`TryGetLineBoundRect`、`TryFindLineAt`、`IsHiddenJoint`、`EditableDamages`、`NoteGraphics.GetSlideBackgroundPath`（均在 `NoteView.cs`）。
- 选区：`GetSelectedNotes`、`GetSelectedLines`、`AddRiders`、`Notes.GetBoundNotes(host)`。
- 操作：`ChangeBulletOperation`（BulletOperations.cs）、`ChangeLineBoundNoteOperation`（LineBoundOperations.cs）、`CompositeOperation`、`InsertLineOperation`/`RemoveLineOperation`、`Insert/RemoveLineChip/LongOperation`。
- 候选值与显示名：`BulletVariants`、`SlideMissingColors`、`HoldVariants`、`EditorDialogUi.TryPromptText`。

## 验证（用户实操）
1. 橡皮擦模式 + 手持 BULLET，右键子弹：
   - 菜单弹出，改样式/Speed 生效。
   - Ctrl+Z 一步撤销。
   - 左键擦除不受影响。
   - 右键空白处无反应。
2. 先框选（选择模式）再切橡皮擦，右键选区内子弹：批量修改（各子弹样式不同时二级菜单不勾选）；右键选区外的子弹：只改一个。
3. 手持 3key，右键 4key HOLD：不弹菜单。手持 3key，右键 3key：段落候选中宽度不合法的项置灰。
4. LINE 改种类后，其上 CHIP 仍显示在线上；撤销后恢复。
5. 网络接口：
   - 框选含 Slide+CHIP+LINE+BULLET 的区域，刷新后 JSON 含 lines/lineChips/lineLongs。
   - 原样“应用 JSON”后谱面不变（CHIP/LINE 未丢失），撤销后一致。
   - 页面标题为 onEDitor。
   - 旧的 `X-Ched-Token` 头仍可写入。
6. 新建含 LINE/CHIP 的模板并插入：LINE/CHIP 一并插入。
