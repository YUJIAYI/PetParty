# W2 交付报告

> 对应验收：`Docs/06-acceptance.md` **2.1 数据分层** + 通用项 G1–G6
> 本文由验收方根据**机器证据**代填（`Docs/media/w2-d1-evidence.md`），你只需要把 §3 的三段用**自己的话**重写一遍——面试时被追问的就是那三段。

---

## D1 · 数据层（2026-12-10）

### 1. 环境与基线

| 项 | 值 |
|---|---|
| Unity | 2022.3.42f1c1，内置管线，EditMode |
| 运行方式 | 隔离副本批处理（不占用在用工程，编辑器开着也能跑） |
| 测试全量 | **56/56**，`failed="0"`（`Docs/media/w2-d1-acceptance-clean.xml`） |
| 行为探针 | **62/62**（56 + 6 条验收探针，`w2-d1-acceptance-probe.xml`） |
| 配置表 | `Assets/Config/furniture.csv` 5 行（1001–1005），`schemaHash 0x6AC07832BEC317D8` |

### 2. 做了什么

- **三层数据**：`FurnitureDef`（静态定义，class，被多件实例共享）/ `FurnitureRecord`（实例，`readonly struct`，只存 `Id/DefId/FormIndex/Pose`）/ `RoomModel`（容器 + `Version` + `Changed` 事件）
- **`Pose2`**：局部平面位姿（XZ + RotY + ScaleIndex），构造时 `Mathf.Repeat` 归一化角度；`Approximately` 用分量差 + `Abs(DeltaAngle)` + 档位相等；`IsValidPose` 挡 NaN/Inf
- **适配器 `ConfigFurnitureDefSource`**：从生成的 `ConfigData.Furnitures` 取行 → 校验（id>0、尺寸>0、`0<min≤max`、placement 合法）→ 映射成 `FurnitureDef`；坏行 `Log.E` + 跳过，不影响其它行
- **`RoomModel` 契约**：`Add` 先校验后写入（失败不脏数据）；`Version` 只在成功时 +1；`SetPose` 位姿没变或非法时返回 false；`Changed` 三类事件带变更后的记录
- **6 条 EditMode 测试**：100 件 / 重复 id / 位姿变更 / 删除 / 事件次数与顺序 / 非法位姿

### 3. 三个关键决定（为什么 / 放弃了什么）

**① `FurnitureRecord` 用 `readonly struct`，改位姿必须 `WithPose` 造新值**

- 决定：记录不可变，任何位姿修改都产生一条新记录，由 `RoomModel` 显式替换字典里的项。
- 为什么：记录放进 `Dictionary` 后，可变 struct 会出现「改了副本、字典里还是旧的」这类静默 bug；值语义 + 只读能让「改了什么」在类型系统层面显式化，也省掉 1000 件实例的堆分配。
- 放弃了什么：放弃「原地改字段」的写法，每次位姿变更都要多写一个 `WithPose` 调用并接受一次结构体拷贝。

**② 适配器放 `PetParty.Gameplay`，而不是 `Scripts/Placement`**

- 决定：数据类留在 `PetParty.Scripts`，把「配置行 → `FurnitureDef`」的适配单独放进新程序集。
- 为什么：`PetParty.Config.Generated` 单向引用 `PetParty.Scripts`，反向引用会形成循环依赖编译不过。所以「同时能看到两边」的代码只能待在第三个程序集里。
- 放弃了什么：放弃「数据 + 适配器一个目录」的直觉布局，也放弃了在 `Scripts` 里直接读配置表的便利。

**③ `SetPose` 失败只返回 `false`、不抛异常；且校验必须校验「新值」**

- 决定：`Add` 用抛异常（离散的提交动作，失败要立刻暴露）；`SetPose` 用返回 `false`（拖动每帧都会调用，抛异常会打断状态机）。两条路径都必须在写入前校验**待写入的位姿**。
- 为什么：位姿没变时返回 false 是幂等设计，W3 的撤销栈靠它避免记录「无意义步数」；非法位姿不写进字典，保证数据层永远是干净真相。
- 放弃了什么：放弃「所有失败都抛」的一致性，代价是调用方要检查返回值；也放弃「在 `Add` 里校验过就够」的侥幸——验收探针抓到过一次「`SetPose` 校验了旧记录」，说明校验必须挂在**写入点**而不是入口点。

### 4. 数据

| 指标 | 值 | 来源 |
|---|---|---|
| 100 件 | `Count=100`、`Version=100` | `Probe_01_Dump100Records` |
| 实例 id | 1..100 连续、无跳号 | `Probe_02_AllocateId_IsContinuous` |
| 真实配置映射 | 5 行 → 5 个 `FurnitureDef`；1003 → `Wall`；1001 = 1.0×0.6 | `Probe_03` |
| 坏行拦截 | `sizeX=0` 行 → `Log.E` + 跳过（剩 2 行） | `Probe_04` |
| 非法位姿 | `NaN` → 拒绝且 `Version` 不变 | `Probe_05` |
| 角度反向 | 90°→45° → 接受且 `Version`+1 | `Probe_06` |
| 场景开销 | 场景 3 个对象、0 个 `MeshRenderer`/`Collider`；`SampleScene.unity` 自 `a0b639a` 起零改动 | `w2-d1-evidence.md §2` |

> 环境口径：Unity 2022.3.42f1c1 / EditMode / 本机 Windows；探针用例总耗时 21 ms（含配置读取，非严谨基准，仅作量级参考）。

### 5. 没做的 / 已知问题

- 读档时恢复 `_locateId`（`EnsureNextIdAbove`）—— 留给 W3 存档
- `FurnitureDef.Kind` 暂存 `string`（`row.Kind.ToString()`）—— 等 2.7 检查链需要分支时再升枚举
- `SetPose` 的失败日志没有节流：D5 拖动时「位姿没变」分支会被每帧触发，届时必须改成**只在非法/找不到时记**，且限流
- `FurnitureRecord.ToString()` 少一个分隔符（输出 `formIndex=0x=…`），只影响调试可读性
- `RoomModelTests.cs` 末尾残留一个空方法 `ConfigFurnitureDefSource_MapsWall()`（无 `[Test]`、无断言），要删掉；「壁挂映射」已由验收探针覆盖，若想自己保留请挪到独立文件并写断言
- 适配器构造时若 `ConfigData.IsReady == false` 会 `Log.E` 并留空表（不抛）——启动失败的报错责任在配置层

### 6. 证据清单

| 文件（`Docs/media/`） | 证明什么 |
|---|---|
| `w2-d1-evidence.md` | 本次验收的**全部机器证据**：环境、源码指纹、测试计数、dump、场景统计、git 记录 |
| `w2-d1-acceptance-clean.xml` | 你的套件 56/56（`failed="0"`） |
| `w2-d1-acceptance-probe.xml` | 56 + 6 条行为探针 62/62，含 100 件 dump 与坏行拦截 |
| `w2-d1-acceptance-probe.log` | 完整批处理日志（含 `Log.E` 与 schemaHash 相关信息） |

> 本次验收不再要求手拍截图：上面四个文件都能被任何人按 `w2-d1-evidence.md §5` 的命令重跑复核。

### 7. 下一步

D2（拾取 + 幽灵）：`Docs/w2-d2-tutorial.md`。开工前先清掉 §5 里的两条小尾巴（空测试、`SetPose` 日志节流）。

---

## D2 · 拾取 + 幽灵（2026-12-15）

### 1. 做了什么

- `PlacementMath`：`SnapToCell`（`floor(p/cell)*cell + cell/2`）、`QuantizeRotation`（15° 步进并归一化到 `[0,360)`）、`ScaleFactor`（档位 → 倍率，夹紧索引）、`RotationY`（只绕 Y）
- `RoomFrame`：局部 XZ ↔ 世界坐标（`TransformPoint` / `InverseTransformPoint`）+ 居中的房间范围判断
- `GroundPicker`：屏幕点 → `ScreenPointToRay` → 与 `y=地面` 的数学平面求交 → 转局部；挡掉「射线平行」「交点在身后」两种退化（R1：不用 `Physics.Raycast`）
- `GhostView`：Cube 幽灵，Layer=Ghost(8)、**无 Collider**、共享 `M_Ghost` 材质、颜色走复用的 `MaterialPropertyBlock`（绿/红）
- `PlacementPreviewer`：每帧 读输入 → 拾取 → 吸附 → 组位姿 → 移动幽灵；**只有 `valid && 鼠标松开` 才 `Commit` 写 `RoomModel`**；Tab 轮换 Def、Q/E 转 15°、滚轮调档
- `RoomBootstrap`：`Start` 里 `Game.Init()` → `ConfigData.PreloadAsync` → 适配器 → `RoomModel` → `Setup`；场景新增 `Room`/`Floor`/`FurnitureRoot`、`Ghost` 层、`M_Ghost.mat`

### 2. 三个关键决定（为什么 / 放弃了什么）

**① 幽灵是渲染对象，不是物理对象：无 Collider + 单独 Layer + MPB**

- 决定：幽灵不参与任何物理与拾取射线，只由 `GhostView` 改 Transform 和 `MaterialPropertyBlock`。
- 为什么：幽灵如果带 Collider，D5 选中家具时射线会先打到它；`renderer.material` 每次会复制材质实例、打断合批，MPB 只改单个 renderer 的属性而共享材质不变。
- 放弃了什么：放弃「用物理碰撞体做合法性判断」的捷径（那会把 R1 踩穿），也放弃「每个幽灵一份材质」的简单写法。

**② 只存局部坐标，世界坐标永远靠 Transform 算出来**

- 决定：`RoomModel` 里存局部 XZ + RotY + ScaleIndex；拾取时世界 → 局部，显示时局部 → 世界；幽灵与家具视图全部挂在 `FurnitureRoot` 下。
- 为什么：房间根移动/旋转后所有家具自动跟随（父子链），无需每帧纠正；存档里也不会有两套真相（对接 R5）。
- 放弃了什么：放弃直接用世界坐标摆物体、放弃在视图层缓存世界位置。

**③ 移动视图每帧跑，写数据只在松手那一刻**

- 决定：`Update` 里只调 `GhostView.SetPose`；`RoomModel.Add` 只在 `valid && GetMouseButtonUp(0)` 时发生。
- 为什么：拖动若每帧写数据，`Version` 每秒涨 60、`Changed` 事件刷屏、W3 撤销栈被「微调」步数塞满。
- 放弃了什么：放弃「按下即落位」的简单交互，代价是提交逻辑要多判一次合法性。

### 3. 数据

| 指标 | 值 | 来源 |
|---|---|---|
| 套件 | **61/61** | `w2-d2-acceptance.xml` |
| 套件 + 验收探针 | **70/70**（9 条探针） | 同上 |
| 相机角度 | 40° / 15° / 90° / 侧向 4 个角度拾取往返误差 < 1e-3 | `P06` |
| 房间根旋转 | 35° / 45° 下坐标往返与幽灵跟随正确 | `P03` / `P08` |
| 禁用 API | `Physics.Raycast` 0 处、`new Material` 0 处 | 静态扫描 |
| 幽灵 | Layer 8、无 Collider、MPB `_Color` 绿(0.25,0.9,0.45)→红(0.95,0.3,0.3) | `P04` |

环境：Unity 2022.3.42f1c1 / EditMode / 隔离副本批处理（2026-12-15 22:58）。

### 4. 没做的 / 已知问题

- **边界/健壮性本轮不判**（按约定）：`_scaleIndex` 未夹紧、`Setup` 在 `_defId` 不存在时不回退首项、`_camera == null` 直接抛、`GhostView` Renderer/材质判空、`RoomFrame` 异常文案等
- **真实鼠标输入链路**（`Input`）batchmode 无法模拟，靠代码走查；手感需你在 Play 里确认
- 正式家具视图（代替 `Commit` 里的占位 Cube）留到 D5
- SAT 重叠判断还没有 —— D3

### 5. 证据

| 文件（`Docs/media/`） | 证明什么 |
|---|---|
| `w2-d2-evidence.md` | 环境、源码指纹、探针清单、静态检查、未验证部分 |
| `w2-d2-acceptance.xml` | 70/70（61 套件 + 9 探针） |
| `w2-d2-acceptance.log` | 批处理完整日志 |

---

## D3 · OBB + SAT（2026-12-17）

### 1. 做了什么

- `Obb2`（`readonly struct`）：`Center / HalfExtents / RotY` + 构造时缓存的 `AxisX/AxisZ`（`Quaternion.Euler(0, RotY, 0)` 取 `right`/`forward` 的 XZ 分量）
- `FromFurniture(Def, Pose, scaleFactor)`：`HalfExtents = Size * scaleFactor / 2`，Center = `Pose2.Pos`，RotY = `Pose2.RotY`
- `ProjectRadius(axis) = hx·|axis·AxisX| + hz·|axis·AxisZ|`
- `Overlaps(other)`：对 `A.AxisX / A.AxisZ / B.AxisX / B.AxisZ` 四条轴逐条做分离检测，**任一条分离立即 false**；4 条都分不开返回 true
- 分离判定 `d >= ra + rb - eps`（`eps = 1e-5`）→ **相切 = 不重叠**
- `Obb2Tests`：12 组（0/15/45/90° × 相切/包含/分离，B 比 A 多转 30° 确保 B 的两条轴也被用到）+ 1 条 1000 次性能用例

### 2. 三个关键决定（为什么 / 放弃了什么）

**① 用 OBB + SAT，不用 AABB**

- 为什么：AABB 在旋转后膨胀，斜放的家具在角落明明有空间也会被判「重叠」；OBB 用半长 + 朝向精确表示，SAT 只需 4 条边法线。
- 放弃了什么：放弃「存 AABB 做快速粗筛、只当结论用」的捷径；也放弃存 4 个角点（派生数据，改姿态要重算）。

**② 相切约定：`d >= ra+rb-eps` 算不重叠**

- 为什么：家具沿格线贴边摆放是合法且常见的，必须定死一个约定并在代码/测试/report 三处一致；`eps=1e-5` 防止浮点抖动。
- 放弃了什么：放弃「必须留缝才放得下」的严格语义（极小重叠会被放过）；对称的另一种约定也可以，但只能选一个。

**③ 4 条轴依次检查、任一轴分离即早退**

- 为什么：两个矩形不相交 ⇔ 存在分离轴；候选只有 4 条边法线；不相交时通常第一条就分开，早退省掉后续计算；1000 次检测实测 0.72ms。
- 放弃了什么：放弃「先算完所有轴再比较」的写法；也放弃了在 `Overlaps` 里现算三角函数的做法（轴在构造时缓存）。

### 3. 数据

| 指标 | 值 | 来源 |
|---|---|---|
| 套件 | **74/74** | `w2-d3-acceptance.xml` |
| `Obb2Tests` | 13 条：12 组 + 1 性能 | 同上 |
| 1000 次 `Overlaps` | **0.72 ms**（< 1ms） | 独立探针（`Obb2.cs` 同指纹） |
| 随机 500 对交叉校验 | 与「4 角点投影 SAT」参考实现 **500/500 一致**、`a.Overlaps(b)==b.Overlaps(a)` | 独立探针 |
| AABB 误判用例 | 45° 方块 + 其 AABB 内的 B → false | 独立探针 |
| 贴边边界 | 恰贴边=false；1.99 重叠=true；2.01 分离=false | 独立探针 |

环境：Unity 2022.3.42f1c1 / EditMode / 隔离副本批处理（2026-12-17 17:08）。

### 4. 没做的 / 已知问题

- 12 组用例之外建议的两条（不同旋转部分重叠断言、AABB 陷阱）未写进测试文件，已由验收探针覆盖
- 两条用例的断言文案复制粘贴错了（写着「相切不算重叠」），不影响结果
- `_eps` 可改 `const`；`_overlapByOne` 返回值语义与命名相反（false=分开），可读性上建议改名
- 空间索引与检查链还没做——D4

### 5. 证据

| 文件（`Docs/media/`） | 证明什么 |
|---|---|
| `w2-d3-evidence.md` | 环境、源码指纹、12 组覆盖表、独立验证结果 |
| `w2-d3-acceptance.xml` | 74/74 |
| `w2-d3-acceptance.log` | 批处理完整日志 |

---

## D4 · 空间索引 + 合法性（2026-12-21）

### 1. 做了什么

- `SpatialGrid`：`Dictionary<long, List<int>>` 格子哈希；`CellKey = ((long)cx << 32) ^ (uint)cz`；`CellRange` 用 OBB 的 `ProjectRadius(right/up)` 算 AABB → `FloorToInt` 得 `x0..x1 × z0..z1` 闭区间；`Insert/Remove/QueryCandidates` 共用；查询用复用的 `HashSet<int>` 去重；`Remove` 清理空桶
- `PlacementValidator`：`PlacementError` 6 码 + `PlacementSurface` + `PlacementHints`；构造时算 `cellSize = 2 × max(max(SizeX,SizeZ)×ScaleMax)`、从 `room.Records` 灌网格、订阅 `RoomModel.Changed`、`Dispose` 退订
- 事件同步：`Dictionary<int,Obb2> _oldObb` 缓存旧 OBB；Added 插新、PoseChanged 删旧插新、Removed 删格并清缓存
- 检查链：`OutOfRoom`（OBB 的 AABB 半径）→ `NotOnFloor/NeedWall`（surface 规则）→ `Blocked`（blocker 列表 SAT）→ `SpatialGrid.QueryCandidates` + `Obb2.Overlaps`（`Overlap`）→ `Ok`
- `PlacementPreviewer`：`valid` 从 `RoomFrame.Contains` 改为 `_validator.Validate(...) == Ok`；`OnDestroy` 调 `Dispose`

### 2. 三个关键决定（为什么 / 放弃了什么）

**① `cellSize = 2 × 最大家具（含 ScaleMax）`；查询是「OBB → AABB → 格子闭区间」**

- 为什么：任意档位的家具每轴最多跨 2 格；查询覆盖的格子数有上界，1000 件下候选 ≤16（验收 ≤20）。用 `ProjectRadius(right/up)` 算 AABB 可处理旋转，用 `FloorToInt` 处理负坐标。
- 放弃了什么：放弃只按中心点查一格（会漏大件/旋转件），放弃用 `(int)` 截断；AABB 比 OBB 大、会多含空格子，交给 SAT 过滤。

**② `Blocked` 用独立 `blockers` OBB 列表，不做进 `RoomModel`**

- 为什么：blocker 不是家具（不存档、不参与 SAT 候选），与 `Overlap` 是两套语义；分开展示两种不同提示，且 W3 交互点占用可扩展来源。
- 放弃了什么：放弃把阻挡区当家具存进 RoomModel 的省事做法。

**③ 校验用事件增量同步 + 缓存旧 OBB**

- 为什么：`PoseChanged` 事件只带新记录，不知道旧 OBB 就删不掉旧格（会留鬼影）；缓存旧 OBB 后 Remove/Insert 对称，验证器里不用每次重建网格。
- 放弃了什么：放弃「每帧从 room.Records 重建索引」的简单但 O(n) 做法。

### 3. 数据

| 指标 | 值 | 来源 |
|---|---|---|
| 仓库套件 | **76/76** | `w2-d4-acceptance.xml` |
| 套件 + 验收探针 | **83/83**（7 条探针） | 同上 |
| 1000 件查询候选 | cellSize=4、40×25 奇整数格点，300 次随机查询 **max 16 / avg 4.18** | `P03` |
| 5 类错误码 | OutOfRoom / NotOnFloor / NeedWall / Blocked / Overlap 全部命中，5 条提示两两不同 | `P04/P05/P07` |
| 检查链顺序 | 边界先于规则、规则先于 Blocked、Blocked 先于 SAT | `P07` |
| 事件同步 | 构造灌入 + Add + 连续两次 PoseChanged + Remove 均正确 | `P06` |

环境：Unity 2022.3.42f1c1 / EditMode / 隔离副本批处理（2026-12-21 19:14）。

### 4. 没做的 / 已知问题

- 按用户要求未补仓库测试：`PlacementValidatorTests` 仍为空，`SpatialGridTests` 仅 2 条；D4 行为判定依赖 7 条验收探针（不入库）
- 残留小项：`using System.Linq;` 未使用、`Added/PoseChanged` 分支 `GetObb2` 调了两次、边界判断未加 eps、`PlacementPreviewer` 日志节流逻辑可优化
- 墙面家具在 W2 仍是 `NeedWall`（D2 只拾取地面），不是 bug

### 5. 证据

| 文件（`Docs/media/`） | 证明什么 |
|---|---|
| `w2-d4-evidence.md` | 环境、源码指纹、探针清单与输出（含 maxCandidates） |
| `w2-d4-acceptance.xml` | 83/83（76 套件 + 7 探针） |
| `w2-d4-acceptance.log` | 批处理完整日志 |

---

## D5 · 状态机 + 集成（2026-12-21，W2 收尾）

### 1. 做了什么

- `PlacementStateMachine`（纯 C#）：4 状态 `Idle / Placing / Dragging / Selected`；`TryStartPlacing / TryPointerDown / TryPointerUp(bool committed, int id) / TryCancel / TrySelect / TryDeselect`；非法转移返回 false、不抛异常；`SelectedInstanceId` 记录选中项
- `PlacementPreviewer` 接入状态机：B 开始摆放、Esc/右键取消、Tab 换 Def（Dragging 时忽略）、Q/E 旋转、滚轮档位、LMB 按下（valid 才进 Dragging）/松手；幽灵显隐由 State 派生
- 唯一写数据点：`Dragging` 松手且 `Validator == Ok` 时 `AllocateId → RoomModel.Add → SpawnPlaceholderView → TryPointerUp(true, id)`；取消/无效松手零写入
- 2.9 验证：20×20 虚拟房间按 1×0.5 地面件规则摆放 100 件，两两 `Obb2.Overlaps` 互检为 0

### 2. 三个关键决定（为什么 / 放弃了什么）

**① 状态机独立成纯 C# 类，不读 Input、不碰 RoomModel/场景**

- 为什么：状态转移可穷举/随机测试；视图只从 `State` 派生；W5 换 Input System 时只改输入适配层，状态机不动。
- 放弃了什么：放弃「把 if(state) 写在 Update 里」的省事写法；代价是 Previewer 要按事件表调用。

**② 唯一写入口放在 Dragging 松手且校验通过时**

- 为什么：Placing/Dragging 只驱动幽灵与 MPB；取消/无效松手没有需要回滚的数据；W3 撤销栈才能「一个完整动作只记一步」。
- 放弃了什么：放弃「按下就 Add、拖动时 SetPose」；放弃提前 `AllocateId`。

**③ 2.9 用机器互检代替录屏**

- 为什么：Validator 已保证每次 Ok 才写入；放完 100 件后用 D3 的 SAT 独立两两互检，是比肉眼看更硬的门槛证据。
- 放弃了什么：放弃手拍 `w2-100items.mp4` 的要求（保留为可选）。

### 3. 数据

| 指标 | 值 | 来源 |
|---|---|---|
| 仓库套件 | **76/76** | `w2-d5-acceptance.xml` |
| 套件 + D5 探针 | **80/80**（4 条） | 同上 |
| 随机操作 | 20000 次状态机乱按，状态始终合法、非 Selected 时 id=0 | `P02` |
| 取消/无效松手 | `Version`/`Count` 前后不变（基准 1 件） | `P03` |
| 100 件 | `Count=100`、`Version=100`、**pairwiseOverlaps=0** | `P04` |

环境：Unity 2022.3.42f1c1 / EditMode / 隔离副本批处理（2026-12-21 22:43）。

### 4. 没做的 / 已知问题

- 仓库未新增 D5 测试（`PlacementStateMachineTests` / `PlacementIntegrationTests` 未建）；2.8/2.9 由 4 条探针 + 代码走查判定
- Q/E 步进从 15° 改成了 30°（与 00-plan 2.4 不一致；建议改回或更新计划）
- `TryPointerUp(false)` 回 `Idle` 而非文档写的 `Placing`（注释也过期）；不影响不卡死/无脏数据，但需统一
- `Setup`/`SelectNextDef` 在 Idle/Selected 也会 `Show` 幽灵（同帧 Update 会 Hide，有一帧切换）
- Previewer 里旧 D2 的 Update 整块被注释保留，建议删除
- 已有家具的选中/拖动仍留到 W3 命令层；`TrySelect` 暂未被 UI 调用

### 5. 证据

| 文件（`Docs/media/`） | 证明什么 |
|---|---|
| `w2-d5-evidence.md` | 环境、源码指纹、4 条探针与输出（含 100 件互检值） |
| `w2-d5-acceptance.xml` | 80/80（76 套件 + 4 探针） |
| `w2-d5-acceptance.log` | 批处理完整日志 |

> **W2 全部 2.1–2.9 通过，Gate（2.5 + 2.9）通过。**
