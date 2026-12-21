# W2-D5 教程 · 状态机 + 集成：Idle / Placing / Dragging / Selected

> 适用：`D:\PetParty\PetParty`（Unity 2022.3.42f1c1，内置管线，Legacy Input）
> 对应验收：`Docs/06-acceptance.md` **2.8 放置状态机 / 2.9 规模（W2 的 Gate 之一）**
> 预计工时：**2h**（概念 20min → 状态机 40min → 接入 Previewer 40min → 100 件验证 20min）
> 交付口径：仓库套件当前 **76** 条；本日建议新增 ~10 条（状态机 7 + 集成 3）→ **约 86/86**（以实际 XML 为准）

---

## 0. 一句话目标

> **把 D2 那套「一直显示幽灵、松手就 Add」的临时驱动，换成一个不会卡死的四状态机：`Idle → Placing → Dragging → Selected`；只有「Dragging 结束时校验通过」才写 `RoomModel`；取消永远不留脏数据；能在房间里放下 100 件且两两不重叠。**

**验收判据（06 原文）**

| 项 | 原文 |
|---|---|
| 2.8 状态机 | 任意操作顺序不卡死；取消后 `RoomModel` 无脏数据 |
| 2.9 规模 | 100 件自由摆放不穿模（W2 Gate，与 2.5 SAT 同时过） |

---

## 1. 开工前 5 分钟检查

| 检查项 | 怎么查 | 不通过会怎样 |
|---|---|---|
| D4 已通过 | 06 的 2.6/2.7 是 ☑；仓库套件 **76/76** | 没有 Validator 就没法「合法性校验」 |
| `PlacementPreviewer` 现状 | D2 的 `Update` 是「每帧拾取→吸附→SetPose→`valid && MouseUp` 就 Commit」 | 没有状态机，任何一次误操作都会直接落数据 |
| Validator 是完整的检查链 | `Validate(def, pose, surface)` 返回 6 种码；`Ok` 才可提交 | 校验只判了一部分，100 件必穿模 |
| 幽灵的显示/隐藏 API | `GhostView.Show/SetPose/Hide`；`SetPose` 不负责显示隐藏 | 状态切到 Idle/Selected 时幽灵还挂在屏幕上 |
| 输入方式 | Legacy Input：`Input.GetMouseButtonDown/Up`、`GetKeyDown` | W5 才切 Input System，今天别引新包 |
| 测试基线 | 先跑一次全量 **76/76** | 加了测试分不清谁挂 |

跑测试命令同前：

```powershell
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "D:\PetParty\PetParty" -runTests -testPlatform EditMode `
  -testResults "D:\PetParty\PetParty\Docs\media\editmode-results.xml" `
  -logFile "D:\PetParty\PetParty\Docs\media\unity-test.log"
```

> 别加 `-quit`；跑前退出编辑器，或按惯例拷到隔离副本跑。

---

## 2. 先懂这 6 个概念

### 2.1 为什么状态机要独立成一个纯 C# 类

如果把「现在能不能拖动 / 现在算不算选中」写在 `PlacementPreviewer.Update` 的 `if` 里，会出三个问题：

1. **没法测**：要构造 Input / 相机 / 幽灵才能测「取消后没写数据」；
2. **漏分支**：每加一个键就多一个 `if`，最后没人知道所有状态 × 所有事件都长什么样；
3. **每帧重算**：视图层为了画红绿要重复判断「我在哪个阶段」。

所以拆出一个**不碰 Input、不碰场景、不碰 RoomModel** 的 `PlacementStateMachine`：它只回答「收到这个事件，状态变不变、什么状态」。Previewer 负责读输入、驱动幽灵、调用 Validator、在正确时机写 RoomModel。

> 一句话：**状态机决定「能干什么」，Previewer 决定「看到了什么、干了什么」**。这样测试里可以一秒跑 1000 次随机事件序列。

### 2.2 四个状态各代表什么

| 状态 | 语义 | 幽灵 | 数据 |
|---|---|---|---|
| `Idle` | 没在放东西，也没选中 | 隐藏 | 不写 |
| `Placing` | 拿着一件新家具，幽灵跟着鼠标找位置 | 显示（红/绿） | **不写** |
| `Dragging` | 鼠标按住了，正在拖动幽灵（松手前还能反悔） | 显示（红/绿） | **不写** |
| `Selected` | 刚刚成功提交了一件家具（`SelectedInstanceId` 记着它） | 隐藏 | 已写入（提交那一刻） |

> 本项目的 `Dragging` 是**新家具的幽灵拖动**（按鼠标拖动期间），已有家具的移动/撤销属于 W3 命令层；`Selected` 先承担「选中刚放下的那件」，给 W3 留 `SelectedInstanceId`。

### 2.3 怎么进入/退出每个状态（事件 × 状态表）

事件就是方法调用；**每格只能有一个去处**，写不出来或重复的分支说明状态设计有问题。

| 当前状态 | `TryStartPlacing()` | `TryPointerDown()` | `TryPointerUp(true, id)` | `TryPointerUp(false)` | `TryCancel()` | `TrySelect(id)` |
|---|---|---|---|---|---|---|
| `Idle` | → `Placing` | — | — | — | — | → `Selected` |
| `Placing` | — | → `Dragging` | — | — | → `Idle` | — |
| `Dragging` | — | — | → `Selected`（写数据后由 Previewer 调） | → `Placing`（丢弃） | → `Idle` | — |
| `Selected` | → `Placing`（开始放下一件） | — | — | — | → `Idle` | — |

- **`—` = 该事件在当前状态被忽略**：方法返回 `false`，状态不变，不抛异常。
- `TryPointerUp(true, id)` 只在 `Dragging` 合法：调用方必须**先**完成 `RoomModel` 写入，再调用它；如果写入抛异常（理论上 Validator 已拦住），不要进 `Selected`。
- `TryCancel()` 在任何活动状态都 → `Idle`；`Selected` 的取消 = 取消选中。
- 进入 `Selected` 时 `SelectedInstanceId = id`；离开 `Selected` 时清 0。

### 2.4 一帧的数据流（先状态，后输入，再提交）

```
Update():
  1. 读取本帧输入（B / Tab / Q/E / 滚轮 / 鼠标按下/抬起 / Esc/右键）
  2. 用状态机把事件转成状态（非法转移自动忽略，不写 if 堆）
  3. 只有 Placing / Dragging 才：
       GroundPicker.TryPick → SnapToCell → 组 Pose2
       Validator.Validate(def, pose, Floor) → error → valid
       GhostView.Show(如未显示) / SetPose(pose, factor, valid)
  4. 只有 Dragging 且「鼠标抬起」才：
       if valid:
           id = RoomModel.AllocateId()
           RoomModel.Add(FurnitureRecord(id, defId, 0, pose))    // ← 唯一写数据点
           stateMachine.TryPointerUp(true, id)                    // → Selected
           GhostView.Hide()
       else:
           stateMachine.TryPointerUp(false)                      // → Placing（丢弃）
  5. 状态切到 Idle/Selected 时 GhostView.Hide()
```

**三个关键点**：

1. **`Placing` 的每次 LMB 按下只有在 `valid` 时才 `TryPointerDown()`**（无效位置直接忽略，别进入拖动）；
2. **拖动中允许变得 illegal**（移出房间/撞到别人），幽灵变红；松手时 false → 丢回 `Placing`，不写数据；
3. **取消（Esc / 右键）直接 `TryCancel()` → Idle**，不写任何东西——因为整个 Placing/Dragging 阶段 `RoomModel` 一个方法都没调过。

### 2.5 为什么这样就「取消无脏数据」

`RoomModel` 的唯一写操作是 `Dragging → Selected` 那一行 `Add`。在此之前：

- `Placing` 只读 `RoomModel`（Validator 的 `TryGet` 只读）；
- `Dragging` 只改 `GhostView` 的 Transform / MPB（表现层）；
- `AllocateId()` 不要在按下时就调（虽然目前它只递增，但**别提前消耗 id**；用之前最好在提交括号里才调）。

所以取消时根本没有需要回滚的东西。**这正是 W3 撤销栈需要的前提**：数据只在「一个完整动作结束」时变一次。

### 2.6 为什么「任意操作顺序不卡死」靠的是忽略表

用户会按出任何顺序：`Esc → Esc → 左键 → 滚轮 → Tab → 右键 → 左键`。如果你在 `Update` 里写 `if (state == Dragging) ... else if (state == Placing) ...` 很容易出现「在 Idle 按左键把状态设成 Selected，但幽灵还是激活的」这种不一致。

用状态机的两条纪律：

1. **所有方法先查当前状态，不属于自己的事件直接 `return false`**（不抛异常、不改状态）；
2. **视图只从 `State` 派生**：`ghost.SetActive(State == Placing || State == Dragging)`；不要维护第二个 `_isGhostVisible` 标志。

测试里可以直接对四种状态分别乱按所有方法，断言每次操作后 `State` 始终是 4 个枚举之一且不抛异常。

### 2.7 100 件不穿模（2.9 Gate）

Validator 已经保证「每放一件都不和现有件重叠」。所以 100 件不穿模 = **协议正确 + 校验完整** 的必然结果，不需要额外算法：

- 凡是 Validator 返回 `Ok` 才写入；
- 写入的位置/旋转与前一件不再改；
- 10×10 放不下 100 件时，测试用更大的虚拟房间（如 20×20）或小 def；**仍然是一个房间**（规模纪律：不加第二个房间，只是测试夹具尺寸大一些）；
- 验收方式：独立探针/测试连续放置 100 件，然后**用 D3 的 `Obb2.Overlaps` 做两两互检**（`i<j`，全部 false），并断言 `Count == 100`。

> 这一步必须有机器证据（或你要录屏也行）：`Tests` 里的集成用例，或验收探针。录制 `w2-100items.mp4` 变成可选。

---

## 3. 目录与文件清单

```
Assets/Scripts/Placement/
    PlacementStateMachine.cs            ← 新增：纯状态机（4 状态 + 转移方法）

Assets/GamePlay/
    PlacementPreviewer.cs               ← 改：用状态机取代 D2 的「每帧直接 Commit」

Assets/Tests/EditMode/
    PlacementStateMachineTests.cs       ← 建议新增：7 条左右
    PlacementIntegrationTests.cs        ← 建议新增：3 条（100 件 / 取消 / 无效松手）
```

**为什么状态机放 Scripts/Placement，不放 Gameplay**：它只用 `enum`/bool，不需要 `MonoBehaviour`、不需要 `Input`、不需要生成物，属于纯逻辑；EditMode 可以直接 `new` 出来测。

---

## 4. `PlacementStateMachine` 签名（照抄）

```csharp
namespace PetParty.Placement
{
    public enum PlacementState { Idle, Placing, Dragging, Selected }

    /// <summary>放置流程状态机：只做状态转移，不读 Input、不碰 RoomModel/场景。</summary>
    public sealed class PlacementStateMachine
    {
        public PlacementState State { get; private set; } = PlacementState.Idle;
        public int SelectedInstanceId { get; private set; }

        /// <summary>Idle/Selected → Placing。</summary>
        public bool TryStartPlacing();

        /// <summary>Placing → Dragging。</summary>
        public bool TryPointerDown();

        /// <summary>Dragging → Selected(commit=true, 记 id) / Placing(commit=false, 丢弃)。</summary>
        public bool TryPointerUp(bool committed, int instanceId = 0);

        /// <summary>Placing/Dragging/Selected → Idle；Idle 下返回 false。</summary>
        public bool TryCancel();

        /// <summary>Idle → Selected（保留给以后选中已有家具用）。</summary>
        public bool TrySelect(int instanceId);

        /// <summary>Selected → Idle。</summary>
        public bool TryDeselect();
    }
}
```

实现要点：

- 每个方法就是 `switch (State)`，不满足就 `return false`；**不要 `throw`**；
- 离开 `Selected` 时清 `SelectedInstanceId = 0`；`TryPointerUp(true, id)` / `TrySelect(id)` 时设置它；
- 状态字段 `private set`，外部只读，避免被随意改；
- 不需要事件/回调（Previewer 每帧读 `State` 派生视图就够了）。如果后面 W3 需要，再加 `event Action<PlacementState, PlacementState>`，不是今天的事。

---

## 5. 把 `PlacementPreviewer` 改成状态机驱动

### 5.1 字段与初始化

```csharp
private PlacementStateMachine _state;   // new PlacementStateMachine()

// Awake 里已有 _roomFrame / _groundPicker / _ghostView
// Setup 里已有 _validator = new PlacementValidator(_roomFrame, room);
// 新增：_state = new PlacementStateMachine();
```

### 5.2 Update 骨架（只写骨架，细节自己填）

```csharp
private void Update()
{
    if (_state == null || _currentDef == null) return;

    HandleGlobalKeys();                  // Tab 切 Def（Dragging 时忽略）、Q/E 旋转、滚轮档位
    HandleActionKeys();                  // B 开始摆放、Esc/右键取消、选中时取消

    bool active = _state.State == PlacementState.Placing || _state.State == PlacementState.Dragging;
    if (!active)
    {
        _ghostView.Hide();
        return;
    }

    if (!_groundPicker.TryPick(Input.mousePosition, out Vector2 local))
    {
        _ghostView.Hide();               // 没打到地面：藏幽灵，不提交
        if (_state.State == PlacementState.Dragging && Input.GetMouseButtonUp(0))
            _state.TryPointerUp(false);  // 松手了但没落点 → 丢弃
        return;
    }

    if (!_ghostView.Visible) _ghostView.Show(_currentDef);

    Vector2 snapped = PlacementMath.SnapToCell(local, _cellSize);
    Pose2 pose = new Pose2(snapped.x, snapped.y, _rotDeg, _scaleIndex);
    float factor = PlacementMath.ScaleFactor(_scaleIndex, _currentDef.ScaleMin, _currentDef.ScaleMax);

    PlacementError error = _validator.Validate(_currentDef, pose, PlacementSurface.Floor);
    bool valid = error == PlacementError.Ok;
    _ghostView.SetPose(pose, factor, valid);
    LogErrorIfChanged(error);            // 提示只在变化时打印

    if (_state.State == PlacementState.Placing)
    {
        if (valid && Input.GetMouseButtonDown(0)) _state.TryPointerDown();
    }
    else if (_state.State == PlacementState.Dragging)
    {
        if (Input.GetMouseButtonUp(0))
        {
            if (valid)
            {
                int id = _roomModel.AllocateId();
                _roomModel.Add(new FurnitureRecord(id, _currentDef.Id, 0, pose));
                SpawnPlaceholderView(id, _currentDef, pose);   // 现有 Commit 里的占位视图
                _state.TryPointerUp(true, id);
                _ghostView.Hide();
            }
            else
            {
                _state.TryPointerUp(false);     // 回到 Placing，丢弃 → 无数据写入
            }
        }
    }
}
```

**HandleActionKeys 的规则**：

| 按键/状态 | Idle | Placing | Dragging | Selected |
|---|---|---|---|---|
| **B**（开始摆放） | `_state.TryStartPlacing()`，`_ghostView.Show(_currentDef)` | 忽略 | 忽略 | `_state.TryStartPlacing()`，`Show` |
| **Esc / 鼠标右键按下** | 忽略 | `_state.TryCancel()`，`Hide` | `_state.TryCancel()`，`Hide` | `_state.TryDeselect()` |
| **Tab**（切 Def） | 允许 | 允许 | 忽略 | 允许 |
| **Q/E / 滚轮** | 忽略 | 允许 | 允许 | 忽略 |

> `Dragging` 时不要切 Def（幽灵正被按住）；`Selected` 时不调 Validator/Ghost（它已经隐藏），只响应 B / Esc。
> 旧代码里的 `if (valid && Input.GetMouseButtonUp(0)) Commit(pose);` 被 `Dragging` 分支取代——**不要保留那行**。

### 5.3 视图与状态的同步纪律

- 幽灵的显示/隐藏只由 `State` 推导：`Placing/Dragging` 显示，其余 `Hide`；不要在别处单独 `Show`/`Hide`（会产生「状态是 Idle 但幽灵亮着」）；
- `Commit` 里 `RoomModel.Add` 后的占位视图只在提交时创建，**提前建视图/提前 `AllocateId`** 都是脏数据；
- 状态机不写 `RoomModel`；Previewer 写完后才调 `TryPointerUp(true, id)`；若 `Add` 抛异常（理论上不该，Validator 已拦截），先 `Log.E` 并 `TryPointerUp(false)`/取消，别进 Selected。

---

## 6. 测试（建议 10 条；不写也行，验收时我用探针替你补）

### 6.1 `PlacementStateMachineTests`（7 条）

| # | 用例 | 断言 |
|---|---|---|
| 1 | `Idle_StartPlacing_GoesToPlacing` | 初始 `Idle`；`TryStartPlacing()` true；`State == Placing` |
| 2 | `Placing_PointerDown_GoesToDragging` | 先 Started；`TryPointerDown()` true；`State == Dragging` |
| 3 | `Dragging_PointerUpCommitted_GoesToSelected` | `TryPointerUp(true, 42)` true；`State == Selected`；`SelectedInstanceId == 42` |
| 4 | `Dragging_PointerUpNotCommitted_BackToPlacing` | `TryPointerUp(false)` true；`State == Placing`；`SelectedInstanceId == 0` |
| 5 | `Cancel_FromEveryState_GoesIdle` | 对 Idle/Placing/Dragging/Selected 分别 `TryCancel()`：前三个 true 且 Idle（Idle 本身 false），后一个 true → Idle；离开 Selected 清 id |
| 6 | `Selected_StartPlacing_And_Select_FromIdle` | Idle→`TrySelect(5)`→Selected(5)；Selected→`TryStartPlacing()`→Placing（清 id） |
| 7 | `InvalidEvents_AreIgnored_NoThrow` | 对每个状态把 6 个方法各调一遍（含非法），不抛异常，最终 `State` 始终是枚举之一 |

### 6.2 `PlacementIntegrationTests`（3 条）

| # | 用例 | 做法 |
|---|---|---|
| 8 | `Place100_NoOverlap` | 200×200？不，按需：房间 20×20，小 def（1×0.5）；循环尝试随机格点，Validator=Ok 时按协议 Add（`TryStartPlacing → TryPointerDown → Validate → Add → TryPointerUp(true,id)`）；到 100 件后**用 `Obb2.Overlaps` 两两互检**全部 false，`Count == 100` |
| 9 | `Cancel_LeavesRoomUntouched` | 记录 `Version`/`Count`；进入 Placing、再进入 Dragging，`TryCancel()`；断言 `Version`/`Count` 未变、`SelectedInstanceId == 0`、状态 Idle |
| 10 | `InvalidRelease_DoesNotWrite` | 拖动到越界/重叠位置后 `TryPointerUp(false)`；断言 `Version`/`Count` 未变、回到 Placing |

> 第 8 条就是 **2.9 Gate** 的机器证据（`w2-100items.mp4` 改为可选）。如果你不写测试，我验收时用探针做同样的检查。

---

## 7. 跑测试与判读

1. 全量应到 **约 `total="86" passed="86" failed="0"`**（76 + 7 + 3，以实际为准）。
2. 重点看：

| 现象 | 原因 | 处理 |
|---|---|---|
| 100 件时失败在 `Count != 100` | 校验没通过就 `TryPointerUp(true)`/跳过了 Add | 只有 Validator=Ok 才 `Add`；按协议推进状态 |
| 两两互检出现重叠 | Validator 的 `Overlap` 没走网格/`Changed` 没同步（回 D4） | 检查 Validator 的 `_oldObb`/Changed；或 `Add` 后状态驱动没继续 |
| 取消后 `Version` 变了 | 在 Placing/Dragging 里调了 `Add`/`SetPose`/`AllocateId` | 所有写操作只放在 `Dragging→Selected` 的 commit 里 |
| 状态机测试永远过 | 空实现 0 断言 | 至少断 `State` 和返回值；别写空测试 |
| `Selected` 后幽灵还亮着 | 只从 State 推导显示（§5.3） | 状态离开 Placing/Dragging 一律 Hide |
| 按住拖动时按 Tab 换件出问题 | Dragging 时没禁止切 Def | 按 §5.2 的表：Dragging 时 Tab 忽略 |

---

## 8. 验收对照与证据

| 06 项 | 通过标准 | 这一天怎么满足 |
|---|---|---|
| **2.8 状态机** | 任意操作顺序不卡死；取消后 `RoomModel` 无脏数据 | 4 状态转移表 + 忽略非法事件；唯一写数据点在 Dragging 松手且 valid；被取消/无效松手零写入；状态机测试 + 集成测试 |
| **2.9 规模（Gate）** | 100 件自由摆放不穿模 | 集成/探针放 100 件；用 `Obb2.Overlaps` 两两互检 + `Count == 100`；`w2-100items.mp4` 可选 |

**证据**（`Docs/media/`）：

| 文件 | 内容 |
|---|---|
| `w2-d5-acceptance.xml` | 全量 EditMode 结果（约 86/86） |
| `w2-d5-evidence.md` | 环境、源码指纹、状态机用例结果、100 件两两互检数量、`Version/Count` 取消前后对比 |
| `w2-100items.mp4`（可选） | 想录就录；不录用上面的机器证据代替 |

> 2.9 是 Gate：**必须**有机器证据或录屏之一；不接受「口头说能放」。

---

## 9. 常见坑

| 症状 | 原因 | 处理 |
|---|---|---|
| 交替按键后幽灵亮着但状态 Idle | 维护了第二个可见性标志 | 只从 `State` 推 `Show/Hide` |
| 按左键直接放了一件，没有 Dragging | 还保留着 D2 的 `MouseUp → Commit` | 删掉旧提交代码，只在 Dragging 分支提交 |
| 取消后 Count/Version 涨了 | 在按下瞬间 `AllocateId`/`Add` | 只挪到 commit 括号里 |
| Dragging 按 Esc 后松手又提交了 | Cancel 时没退出 Dragging/没清输入 | Cancel 立即置 Idle；松手分支只处理 Dragging |
| 拖动中鼠标移出地面幽灵消失但松手仍提交 | `TryPick` 失败时没置 invalid | `TryPick` 失败按 invalid 处理；松手 `TryPointerUp(false)` |
| `Selected` 后不知道放没放成功 | `TryPointerUp(true,id)` 没传 id | 传 `id`；`SelectedInstanceId` 记着 |
| 状态机方法抛异常/卡死 | 没做状态检查 | 每个方法先查 State，非法返回 false |
| 100 件放不下（总是找不到位置） | 房间 10×10 太挤/只有一种 def | 测试夹具用 20×20 虚拟房间、小 def；不是一个房间多个副本 |

---

## 10. 自查清单（交之前逐条打勾）

- [ ] `PlacementStateMachine` 是纯 C#（不 using UnityEngine.Input/场景对象），4 个状态
- [ ] 6 个转移方法按 §2.3 表实现；非法转移返回 false 不抛
- [ ] `Previewer` 删除旧 `MouseUp→Commit`，Commit 只在 `Dragging` 且 valid 时
- [ ] 幽灵显隐只由 State 派生；Idle/Selected 时隐藏
- [ ] Cancel/Esc/右键：Placing/Dragging/Selected → Idle，不写数据
- [ ] `Dragging` 时 Tab 切 Def 被忽略
- [ ] 100 件集成验证：`Count == 100` 且 `Obb2.Overlaps` 两两 false
- [ ] 取消前后 `Version`/`Count` 不变
- [ ] 全量约 86/86（以实际为准）；证据 `w2-d5-acceptance.xml` + `w2-d5-evidence.md`
- [ ] `w2-report.md` 追加 D5 小节，写清「唯一写数据点在 commit」与「Cancel 为何无脏数据」

---

## 11. 卡住了怎么分诊

| 症状 | 先看 | 大概率原因 |
|---|---|---|
| 编译错：`PlacementStateMachine` 找不到 | §3 | 文件不在 `Scripts/Placement/` |
| 按 B 没反应 | §5.2 | `_state == null`（Setup 没 new）或 `_currentDef == null` |
| 幽灵不出现 | §5.3 | 状态是 Idle/Selected，或 `TryPick` 失败 Hide 后没恢复 |
| 点击后进了 Selected 但没看到占位件 | §5.2 | Commit 分支顺序错：先 `TryPointerUp` 再 Add 后没建视图 |
| 100 件互检有重叠 | D4 Validator | 回查网格同步/`Overlap`/`ignoreInstanceId` |
| 状态机测试全绿但问题还在 | — | 测试断言太弱（只断不抛）；补断 `State`/`Version`/`Count` |
| 不知道如何处理 Esc 与右键 | §5.2 | 二者都是 Cancel；`Selected` 下是 Deselect |

---

## 附录 A：参考实现（先自己写，卡住 30 分钟再看）

<details>
<summary>展开看状态机核心</summary>

```csharp
using System;

namespace PetParty.Placement
{
    public enum PlacementState { Idle, Placing, Dragging, Selected }

    public sealed class PlacementStateMachine
    {
        public PlacementState State { get; private set; } = PlacementState.Idle;
        public int SelectedInstanceId { get; private set; }

        public bool TryStartPlacing()
        {
            if (State != PlacementState.Idle && State != PlacementState.Selected) return false;
            State = PlacementState.Placing;
            SelectedInstanceId = 0;
            return true;
        }

        public bool TryPointerDown()
        {
            if (State != PlacementState.Placing) return false;
            State = PlacementState.Dragging;
            return true;
        }

        public bool TryPointerUp(bool committed, int instanceId = 0)
        {
            if (State != PlacementState.Dragging) return false;
            if (committed)
            {
                State = PlacementState.Selected;
                SelectedInstanceId = instanceId;
            }
            else
            {
                State = PlacementState.Placing;
                SelectedInstanceId = 0;
            }
            return true;
        }

        public bool TryCancel()
        {
            if (State == PlacementState.Idle) return false;
            State = PlacementState.Idle;
            SelectedInstanceId = 0;
            return true;
        }

        public bool TrySelect(int instanceId)
        {
            if (State != PlacementState.Idle || instanceId <= 0) return false;
            State = PlacementState.Selected;
            SelectedInstanceId = instanceId;
            return true;
        }

        public bool TryDeselect()
        {
            if (State != PlacementState.Selected) return false;
            State = PlacementState.Idle;
            SelectedInstanceId = 0;
            return true;
        }
    }
}
```

</details>

---

## 附录 B：这一天的 4 个面试问题

1. **为什么要有独立的状态机？** → 状态转移可穷举测试；视图层只读状态；W5 换 Input System 时只改输入适配，状态机不动（R6）。
2. **「提交才写数据」指的是哪一行？** → `Dragging` 松手且 Validator=Ok 时的 `RoomModel.Add`；Placing/Dragging 只驱动幽灵，Cancel/无效松手零写入。
3. **为什么 W2 的 Dragging 只是拖幽灵，不做移动已有家具？** → 移动已有家具涉及撤销命令、存档、版本号，属于 W3 命令层；D5 只要把状态循环与「唯一写入口」打通。
4. **2.9 的 100 件不穿模怎么验证？** → 每次 Add 前 Validator 必须 Ok，放完 100 件后用 `Obb2.Overlaps` 两两互检全 false + `Count==100`；D3 的 SAT 是这段验证的工具。

---

*本文件是 W2-D5 的施工图。卡住先看 §11 分诊表，再翻附录 A。*
