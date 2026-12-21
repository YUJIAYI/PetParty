# W2-D5 验收证据（机器生成，非截图）

> 对应 06 **2.8 状态机 / 2.9 规模（W2 Gate）**。
> 按你的要求，本轮不补仓库测试；行为验证用隔离副本里的 4 条验收探针完成（不入库）。

## 0. 环境与快照

| 项 | 值 |
|---|---|
| Unity | 2022.3.42f1c1，`-batchmode -nographics`，EditMode |
| 运行方式 | 隔离副本 `D:\PetParty\_acceptance_d5`（不碰在用工程） |
| 快照时间 | 2026-12-21 22:43 |
| 源码指纹（SHA256 前 12） | `PlacementStateMachine.cs 206E2B771B34` / `PlacementPreviewer.cs A05FA47BD62C` |

## 1. 测试结果

`Docs/media/w2-d5-acceptance.xml`：

```
total="80" passed="80" failed="0"
```

| 组成 | 条数 | 结果 |
|---|---|---|
| 仓库套件（W1/W2-D1~D4） | 76 | 76/76 |
| 验收探针 `D5AcceptanceProbe` | 4 | 4/4 |

> 仓库里没有新增 D5 测试（`PlacementStateMachineTests` / `PlacementIntegrationTests` 未建）；2.8/2.9 由下列探针 + 代码走查判定。

## 2. 探针证明了什么

| 探针 | 对应 | 断言 / 输出 |
|---|---|---|
| `P01_StateMachine_BasicTransitions` | 2.8 | 初始 Idle；Idle→Placing→Dragging→Selected（id=42）；Selected→Placing 清 id；Placing→Idle；Idle 取消返回 false |
| `P02_StateMachine_AllInvalidTransitionsIgnored_AndFuzz` | 2.8 | 非法转移返回 false 不改状态；**20000 次随机操作**后状态始终为合法枚举，非 Selected 时 `SelectedInstanceId == 0` |
| `P03_Protocol_CancelAndInvalidRelease_NoWrites` | 2.8 | Placing 取消、Dragging 取消、Dragging 无效松手：`Version` 与 `Count` 均不变（基准 1 件） |
| `P04_Place100_NoOverlap` | **2.9 Gate** | 20×20 虚拟房间、1×0.5 地面件、10×10 网格依次经协议放置 100 件；`Count=100`、`Version=100`；用 D3 的 `Obb2.Overlaps` 两两互检 **pairwiseOverlaps=0** |

## 3. 代码走查（Previewer 的写数据点）

`Assets/GamePlay/PlacementPreviewer.cs`：

- 唯一 `RoomModel` 写操作在 `Dragging` 状态、`Input.GetMouseButtonUp(0)` 且 `valid` 的分支里：
  `AllocateId → Add → SpawnPlaceholderView → TryPointerUp(true, id)`；
- `Placing` 只 `TryPointerDown()`；取消（Esc / 右键 up）→ `TryCancel()`/`TryDeselect()` + `GhostView.Hide()`；
- 幽灵显示只在 `Placing/Dragging`（`active` 为真）期间；Idle/Selected 每帧 `Hide`。

因此「取消无脏数据」成立：Placing/Dragging 阶段没有调用任何 `RoomModel` 写方法。

## 4. 非阻塞偏差（建议 W3 前处理）

1. **Q/E 旋转步进从 15° 改成了 30°**（`PlacementPreviewer.HandleGlobalKeys` 现在 `±30f`）——与 00-plan 2.4「旋转 15° 步进」及 D2 已验收行为不一致；要么改回 `15f`，要么更新 00-plan/报告并说明理由。
2. **`TryPointerUp(false)` 回 `Idle` 而不是教程写的 `Placing`**（`PlacementStateMachine.cs` 注释还写着 `Placing(commit=false)`）——不影响 2.8 的「不卡死/无脏数据」（按 B 可重新开始），但代码与文档需统一。
3. `Setup` 与 `SelectNextDef` 在 `Idle/Selected` 时也会 `_ghostView.Show`（同帧随后被 Update 的 `Hide` 抵消）——有一帧闪烁，可改成只在 Placing/Dragging 时 Show。
4. `TrySelect(int instanceId)` 允许 `instanceId <= 0`；目前 Previewer 没用到，留待选中已有家具时再收紧。
5. `PlacementPreviewer.Update` 里的旧 D2 实现被整块注释保留（52–89 行），建议删除避免误导。

## 5. 复现

```powershell
$src = 'D:\PetParty\PetParty'; $dst = 'D:\PetParty\_shadow'
robocopy "$src\Assets" "$dst\Assets" /MIR /NFL /NDL /NJH /NJS
robocopy "$src\ProjectSettings" "$dst\ProjectSettings" /MIR /NFL /NDL /NJH /NJS
robocopy "$src\Packages" "$dst\Packages" /MIR /NFL /NDL /NJH /NJS
# 把探针文件拷进 $dst\Assets\Tests\EditMode\ 后：
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath $dst -runTests -testPlatform EditMode `
  -testResults "$dst\Logs\r.xml" -logFile "$dst\Logs\r.log"
```
