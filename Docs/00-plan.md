# PetParty 八周实施计划（v2：手写 → 接入）

> **双轨制**：W1–W4 **手写**，把原理吃透（放置、命令、存档、交互、合批、输入抽象）；
> W5–W6 **逐个接入** Addressables / Input System / URP / xLua，每接一个都留前后对比；
> W7–W8 玩法与运营收尾。
>
> 配套学习卡：[05-tech-track.md](./05-tech-track.md)（每个技术的原理 / 接入步骤 / 验证 / 话术）
>
> 交付方式：你实现，我按本文件逐条验收。每条「验收」都是可勾选的客观标准。

---

## 0. 一页总览

### 0.1 里程碑

| 周 | 主题 | 工时 | 交付物 | 过关门槛（Gate） |
|---|---|---|---|---|
| W1 | 观测底座 + 五问 | 5.5h | `FrameProbe` + 五问答卷 + 四张「预告卡」 | 五问 ≥20/25；FrameProbe 可用 |
| W2 | **建造核心（放置）** | 21h | 可自由摆放的房间 | 100 件不穿模；5 类非法各有提示 |
| W3 | **撤销/存档 + 交互层** | 22h | 可撤销、可存读、可交互 | 200 步撤销稳定；存档跨 3 版；20 交互点可切换 |
| W4 | **性能 + UI 性能 + 手柄** | 19h | 千件场景 + 对比报告 | 1000 件 ≥30fps、稳态 0 GC、3 张对比图 |
| W5 | **接入 A：Addressables + Input System** | 14h | 资源/输入换成官方实现 | Provider 替换零改动；手柄热插拔正确 |
| W6 | **接入 B：URP + xLua** | 16h | 管线迁移 + Lua 逻辑层 | 画面正常、描边可开关；改 Lua 不重编包 |
| W7 | 形态变形 + 增量同步 | 14h | 可变形家具 + 双端一致 | 3 形态正确；断线 3s 重连一致 |
| W8 | **系统 UI + 活动 + 收尾** | 16h | 背包/任务/红点/虚拟列表/活动 | 500 格滚动 0 GC；改表即生效 |
| — | 缓冲/复盘 | 8h | 录屏 + README | 5 分钟演示能一条过 |

**总计 ≈ 129h**（16h/周 × 8 周）。

### 0.2 关键路径

```
W1 原理+底座 ──→ W2 放置 ──→ W3 命令/存档/交互 ──→ W4 性能 ──→ 【面试可用】
                    │              │                  │
                    │              └──→ W5 Addressables + Input System
                    │                          │
                    │                          └──→ W6 URP + xLua
                    │                                    │
                    └──────────────→ W7 变形/同步 ──→ W8 UI/活动
```

**硬依赖**：W2 → W3 → W4；接入必须**逐个来**，不要四个一起上（见 05 文档 §0）。
**可砍**：W7、W8；W6 的 URP/xLua 可降级为「原理卡 + 30 分钟验证」。

### 0.3 工时分配

| 类别 | 工时 | 占比 |
|---|---|---|
| 手写核心（放置/命令/存档/交互） | 69h | 53% |
| 接入与对比（4 个技术） | 30h | 23% |
| 性能与量化 | 19h | 15% |
| 文档/录屏/复盘 | 11h | 9% |

---

## 1. 双轨原则

### 1.1 现状（已确认）

| 项 | 值 | 影响 |
|---|---|---|
| Unity | **2022.3.42f1c1** | 对应 URP 14.0.x / Input System 1.7.x / Addressables 1.21.x |
| 渲染 | Built-in RP | W1–W4 用内置合批；W6 迁 URP |
| DI | Reflex 14.4.0 | `Game.Container` 直接用 |
| 框架 | PetParty M0 已落地 | `Game/EventBus/ResLoader/PoolManager/UIManager/Timer/Config` + 5 组测试 |
| 资源 | `IAssetProvider`（当前 Resources 实现） | W5 换 Addressables，**ResLoader 不应改** |
| 输入 | Legacy Input + EventSystem | W4 写 `IInputSource` 抽象，W5 换 Input System |
| 热更 | 无 xLua | W6 接入，`ILogicModule` 作为边界 |

### 1.2 手写版 ↔ 接入版 对照

| 技术 | 手写版（W1–W4） | 接入版（W5–W6） | 接入要证明什么 |
|---|---|---|---|
| 资源 | `ResLoader` 引用计数 + `IAssetProvider` | Addressables catalog + handle | 抽象边界成立：换实现，业务零改动 |
| 输入 | `IInputSource` / `InputRouter` | Input System Action Map | 设备与动作解耦，多设备同一套逻辑 |
| 渲染 | 内置合批三件套 | URP + Renderer Feature + SRP Batcher | 管线可插拔；新约束（MPB 冲突） |
| 脚本 | `ILogicModule` 接口 | xLua 纯 Lua 逻辑层 | 逻辑/框架分层，热更边界 |

### 1.3 为什么必须是这个顺序

1. **先有抽象，再换实现**——否则接入变成重写；
2. **先有性能基线，再换管线**——否则 URP 前后无法对比；
3. **一次只接一个**——四个一起上，你会在配置/材质/输入/Lua 之间来回跳，学不到链路；
4. **每个接入都产出对比表**（05 文档 §5）——这是面试时「为什么用它」的唯一硬证据。

---

## 2. W1｜原理卡片 + 观测底座（7h）

### 2.1 目标

把 M0 变成能辩护的资产；同时用**最低成本**建立四个技术的「心智模型」（只读概念，不动手）。

### 2.2 知识点

| # | 知识点 | 时长 | 核心内容 | 验收 |
|---|---|---|---|---|
| 1.1 | 读懂 M0 调用链 | 2h | 按 `Game.Init → GameServices → EventBus/ResLoader/UIManager/Config` 读。三处重点：`Dispatch` 先 `Snapshot()`；`ResLoader` 的 `RefCount + Keep`；`UIManager.Open` 的异步 + 栈 | 口述 5 个「为什么」，每个 30 秒 |
| 1.2 | 四张「预告卡」 | 0.5h | 每个技术只写 3 行：**管什么 / 现在用什么替代 / 我猜它解决什么问题**。不画图、不答题——图与 12 题挪到 W5/W6 **接入之后**验收（见 [w1-tech-cards.md](./w1-tech-cards.md) 的「阶段二」） | 三行写得出即可，不计分 |
| 1.3 | `FrameProbe` | 2h | FPS（EMA，α≈0.1）+ GC 增量（`GC.GetTotalMemory(false)` 差值）+ 实体数/交互点数 | 与 Profiler 同量级（±20%） |
| 1.4 | 验收表 | 1h | `Docs/06-acceptance.md` **已由我准备好**：你只需每周把对应行「结果」改成 `☑/✗`，并在 `Docs/media/` 按 §12 规范附证据 | 看板状态与实际一致 |

### 2.3 必须讲清的坑

`GC.GetTotalMemory(false)` 差值 = 「本帧新分配 − 本帧回收」，是**上界近似**：它把「已分配未回收」的垃圾也算进去。精确每帧分配必须 **Development Build + Profiler 的 `GC.Alloc` 通道**。这个区别讲不清，W4 的「0 GC」会被问穿。

### 2.4 交付物

`Scripts/Diagnostics/FrameProbe.cs`、`Docs/w1-five-whys.md`（填完）、`Docs/w1-tech-cards.md`（**只填阶段一：每技术 3 行预告**）、`Docs/w1-report.md`。

> 五道题的**作答卷**在 [w1-five-whys.md](./w1-five-whys.md)：直接在空行里写，写完发我逐题打分（≥20 分进 W2）。
> 四张技术卡分两阶段：**W1 只写「阶段一」三行预告**（不画图、不答题）；**阶段二的图 + 12 题挪到 W5/W6 接入后验收**——没接过的东西画不出真图，先画只会变成抄概念。

> **计划外加分（已发生）**：配置表管线升级（[07-config-pipeline.md](./07-config-pipeline.md)：表头即 schema、代码生成、CSV/二进制双模式、`ConfigCreateTableWindow`/`Rebuild All`）。它不属于 W1 Gate，但直接喂给 W2.1 的 `FurnitureDef`（`Config/furniture.csv` 已是现成数据源）。

---

## 3. W2｜建造核心：放置（21h）

### 3.1 目标

做出「能用鼠标把家具放进房间、任何角度都不穿模」的最小闭环。

### 3.2 知识点

| # | 知识点 | 时长 | 核心内容（照着写） | 验收 |
|---|---|---|---|---|
| 2.1 | 三层数据建模 | 3h | `FurnitureDef`（静态：id/尺寸/形态/规则）、`FurnitureRecord`（运行时：instanceId/defId/formIndex/pos/rotY/scaleIndex）、`RoomModel`（Dict + 空间索引 + version）。**只存能重建世界的最小集** | 加家具只改 `RoomModel`，场景无手摆物体 |
| 2.2 | 坐标与位姿 | 2h | 局部坐标；只绕 Y（`float rotY`）；高度查地面；缩放走 `scaleIndex` 档位表（连续缩放会让碰撞/交互点每帧重算） | 移动/旋转房间根，家具跟随正确 |
| 2.3 | 幽灵预览 | 2h | 单独 Layer `Ghost`、半透明、无 Collider；合法性用 `MaterialPropertyBlock` 改色（**不要 `new Material`**） | 原物体不动、幽灵跟随、红绿即时 |
| 2.4 | 拾取与网格吸附 | 3h | 屏幕点 → `ScreenPointToRay` → 与 `y=地面` 的 `Plane` 求交 → 转局部；`p' = floor(p/cell)*cell + cell/2`；旋转 15° 步进 | 任意角度落点正确、无抖动 |
| 2.5 | **OBB 相交（SAT）** | 4h | 4 条轴（各自两边方向）；`r = hx·|dot(axisX,axis)| + hz·|dot(axisZ,axis)|`；`|dot(cb-ca,axis)| > ra+rb` 即分离；**任一轴分离就早退** | 12 组用例全过；1000 次 < 1ms |
| 2.6 | 空间索引（网格 hash） | 2h | `cellSize = 2×最大家具`；`key=((long)cx<<32)^(uint)cz`；插入覆盖 bbox 所有格；查询合并去重 | 1000 件单次查询候选 ≤ 20 |
| 2.7 | 合法性检查 | 2h | 返回**错误码**：`Ok/OutOfRoom/Overlap/Blocked/NotOnFloor/NeedWall`；检查链 便宜→贵（边界→规则→粗筛→SAT） | 5 类非法各有不同提示 |
| 2.8 | 放置状态机 | 2h | `Idle→Placing→Dragging→Selected`；一帧：读输入→移动幽灵→校验→**提交才写数据** | 任意顺序不卡死；取消无脏数据 |

### 3.3 过关问题

1. 为什么不用 AABB？——旋转后包围盒膨胀 → 误判。
2. 为什么不用 `Physics.Raycast` 拾取？——家具可能无 Collider，层与命中排序不可控。
3. 网格 cell 怎么定？——约 2 倍最大物体，兼顾候选数与内存。
4. 为什么「移动幽灵」与「写数据」分开？——前者每帧跑，后者只在提交跑，否则撤销栈被污染。

### 3.4 交付物

`Scripts/Placement/`（`RoomModel`、`PlacementController`、`PlacementValidator`、`SpatialGrid`、`Obb2`）、`Tests/EditMode/`（`ObbTests` 12 例、`SpatialGridTests`、`PlacementValidatorTests`）、`Docs/w2-report.md`、100 件录屏。

> **程序集修正（2026-12-09）**：`PetParty.Config.Generated` 单向引用 `PetParty.Scripts`，所以 `Scripts` 不能反向引用生成物——把 `FurnitureRow` 映射成 `FurnitureDef` 的 `ConfigFurnitureDefSource` **不能放 Scripts**。改为新建 `Assets/Gameplay/`（asmdef `PetParty.Gameplay`，引用 `PetParty.Scripts` + `PetParty.Config.Generated`），数据类仍在 `Scripts/Placement/`。详见 [w2-d1-tutorial.md](./w2-d1-tutorial.md) §3。

> **D2 调整（2026-12-10）**：`PlacementController` 在 D2 先落地成 `GamePlay/PlacementPreviewer.cs`（Gameplay 程序集，临时直连提交），D5 再换成 `PlacementStateMachine`；纯数学拆到 `Scripts/Placement/PlacementMath.cs` 以便 EditMode 测试。详见 [w2-d2-tutorial.md](./w2-d2-tutorial.md) §3。
>
> 同日完成结构重构：`Assets/RoomKit/Runtime/` → `Assets/Scripts/`，`Assets/RoomKit/<X>/` → `Assets/<X>/`（Config/Editor/Resources/Samples/Tests），程序集 `RoomKit.*` → `PetParty.*`，命名空间 `RoomKit.*` → `PetParty.*`，Product Name → `PetParty`。

---

## 4. W3｜撤销/存档 + 交互层（22h）

### 4.1 目标

让摆放变成**可回退、可持久、可交互**的系统。

### 4.2 知识点

| # | 知识点 | 时长 | 核心内容（照着写） | 验收 |
|---|---|---|---|---|
| 3.1 | 命令模式 | 4h | `ICommand{Do,Undo}`；`Place/Remove/Transform/Composite`；**拖动结束才入栈**；多选用 `Composite` 合成一步；新操作清空 redo | 200 步撤销/重做后逐字段一致 |
| 3.2 | 撤销栈内存 | 2h | 命令池化；只存差异（旧/新位姿），不存整房间快照 | 200 步内存增长 < 1MB |
| 3.3 | 存档与迁移 | 4h | `version + records`；JSON；逐版本迁移链（v1→v2→v3）；**结构只增不改语义**；失败回默认 + 上报 | 1000 件 < 50KB；v1 能读进 v3 |
| 3.4 | 读档重建 | 2h | 先建数据再建视图；坏记录跳过计数；校验「记录数 == 视图数」 | 删一条记录不崩、有告警 |
| 3.5 | 交互点 | 3h | `InteractPoint{type,priority,offset,occupiedBy}`；`TryOccupy/Release`；`type` 驱动提示图标 | 20 个点正确显示/占用/释放 |
| 3.6 | **交互选择器** | 4h | 候选 → 过滤 → 打分 `w1·(1-d/R)+w2·dot(facing)+w3·priority-w4·occluded` → **滞回**（新目标需 >1.2 倍才切） | 走动不抖；遮挡降权正确 |
| 3.7 | 提示 UI | 3h | 世界→屏幕；提示对象池化（同屏 ≤3）；图标随输入设备切换（W5 接 Input System 后由事件驱动） | 跟随不抖；插拔手柄图标变 |

### 4.3 过关问题

1. 为什么拖动结束才入栈？——否则一次拖动上百条命令，撤销一次只退一帧。
2. 为什么存差异不存快照？——1000 件 × 每次操作 = 内存爆炸。
3. 打分为什么滞回？——阈值抖动会让高亮在相邻物体间跳。
4. 存档为什么只存最小集？——派生数据可重建，存了要维护两套真相。

### 4.4 交付物

`Scripts/Commands/`、`Scripts/Save/`、`Scripts/Interaction/`；测试 `CommandStackTests`（200 步）、`SaveMigrationTests`（v1→v3）、`InteractScoringTests`；`Docs/w3-report.md`。

---

## 5. W4｜性能 + UI 性能 + 手柄（19h）

### 5.1 目标

把「能跑」变成「扛得住」，并产出**接入前的性能基线**（W6 要用它对比 URP）。

### 5.2 知识点

| # | 知识点 | 时长 | 核心内容 | 验收 |
|---|---|---|---|---|
| 4.1 | 合批与实例化（内置） | 4h | ① 静态 `CombineMeshes`；② 同 mesh+material 走 Instancing（`MaterialPropertyBlock` 传逐实例数据）；③ 动态合批有顶点上限，别指望扛千件 | 1000 件 DrawCall < 50 |
| 4.2 | 剔除/LOD/分帧 | 3h | 房间分块，视锥外整块关闭（收益最大）；远处 LOD；每帧最多实例化 N 个 | 进房间单帧 < 16ms |
| 4.3 | 稳态 0 GC | 3h | 禁闭包/LINQ/每帧字符串/装箱/每帧 `GetComponent`/`Camera.main`；池化；缓存引用 | 稳态 `GC.Alloc=0`（截图） |
| 4.4 | UGUI 重建机制 | 4h | 改一个 `Graphic` → 整 Canvas 网格重建；`LayoutGroup` 每次变更 Rebuild；图集不同打断合批；阴影/描边放大 overdraw | 能解释「改一个数字整页卡」 |
| 4.5 | 对比实验 | 3h | 单 Canvas vs 分层；开/关 LayoutGroup；同图集 vs 多图集。记 CPU/重建/DrawCall | 3 张截图 + 一页结论 |
| 4.6 | 输入抽象 `IInputSource` | 2h | 把「键鼠/手柄」的读取收进一个接口：`Move/Confirm/Cancel/Rotate`；业务层只依赖接口 | 换实现不影响业务（W5 验证） |

> **注意**：4.6 不是「做手柄导航」，而是「**为接入 Input System 留缝**」。真正的手柄导航在 W5 接入后由 `Selectable` 完成。

### 5.3 过关问题

1. 为什么改一个 Text 会让整页重建？——Canvas 是合批与重建的粒度。
2. 动静分离的代价？——多一个 Canvas 就多一次 DrawCall/重建边界。
3. Instancing 什么时候不生效？——材质不同、逐实例属性、Shader 未开 instancing。
4. 0 GC 最容易破功的地方？——闭包、字符串、装箱、`foreach`。

### 5.4 交付物

`Docs/perf-report.md`（三组对比 + 截图）、`Docs/w4-report.md`、千件场景录屏、`IInputSource` 接口。

---

## 6. W5｜接入 A：Addressables + Input System（14h）

### 6.1 目标

把「手写版」换成官方实现，**业务层零改动**——这是抽象价值的唯一证明。

### 6.2 任务

| # | 任务 | 时长 | 要点 | 验收 |
|---|---|---|---|---|
| 5.1 | Addressables 接入 | 7h | 装包 → 分组（config/furniture/ui）→ 写 `AddressablesAssetProvider` → 切 `Game.Init` → 本地 Hosting 模拟远程 → Analyze 去重 | `ResLoader` 零改动；无 duplicate；远程断网有兜底 |
| 5.2 | Input System 接入 | 5h | 装包 → `Active Input Handling = Both` → 建 `PetParty.inputactions`（Player/UI 两张 Map）→ 写 `InputSystemSource : IInputSource` → `InputSystemUIInputModule` | 键鼠/手柄都能完成放置+撤销；热插拔图标切换 |
| 5.3 | 对比记录 | 2h | 按 05 文档 §5 填表：代码行数/改动面/bundle 数/加载耗时/内存/新增约束 | 两张表 + 结论各一句 |
| 5.4 | 两张技术卡（**阶段二**） | 2h | Addressables / Input System：结构图 + 3 道必答题 + 前后对比；**回头对照 W1 阶段一写的三行预告，标出「猜错的地方」** | 每张 8 分，两张合计 ≥12/16 |

### 6.3 顺序与坑

- **先 Addressables 后 Input System**：前者改资源，后者改输入，互不干扰；
- Addressables 在编辑器默认 `Use Asset Database` 模式，**测包体必须切 `Simulate Groups` 或真机**；
- Input System 的 `Both` 模式会让两套输入**同时响应**，必须用 `enabled` 明确二选一；
- 提示图标切换挂 `InputSystem.onDeviceChange`，不要轮询。

### 6.4 交付物

`AddressablesAssetProvider.cs`、`InputSystemSource.cs`、`PetParty.inputactions`、`Docs/w5-report.md`（两张对比表）、远程加载录屏。

---

## 7. W6｜接入 B：URP + xLua（16h）

### 7.1 目标

补齐「渲染管线可插拔」与「逻辑热更」两个叙事；同时用 W4 的基线做前后对比。

### 7.2 任务

| # | 任务 | 时长 | 要点 | 验收 |
|---|---|---|---|---|
| 6.1 | URP 迁移 | 5h | 装 14.0.x → 建 URP Asset + Renderer → 升级材质 → Frame Debugger 看 Pass 顺序 | 画面正常、无粉材质 |
| 6.2 | 描边 Renderer Feature | 4h | `ScriptableRendererFeature` + `ScriptableRenderPass`，插在 `AfterRenderingOpaques`，只画 `Outline` 层（背面扩张） | Feature 可开关、只影响 Outline 层 |
| 6.3 | xLua 接入 | 5h | 拷 xLua → `LuaEnv` + `AddLoader` → `[LuaCallCSharp] GameApi` → 家具交互流程搬 Lua → Generate Code | 改 `.lua` 不重编包生效（录屏） |
| 6.4 | 对比记录 | 2h | 内置 vs URP：DrawCall/SetPass/帧时间；C# vs Lua：1 万次调用耗时、Lua GC 峰值 | 两张表 + 结论 |
| 6.5 | 两张技术卡（**阶段二**） | 2h | URP / xLua：结构图 + 3 道必答题 + 前后对比；对照 W1 的预告，标出「猜错的地方」 | 每张 8 分，两张合计 ≥12/16 |

### 7.3 必须踩的坑（踩到才算学会）

- **`MaterialPropertyBlock` 与 SRP Batcher 冲突**：W2.3 的幽灵染色会让物体退出 SRP Batcher 批次。解决办法：共享材质 + 顶点色/UV 通道传状态，或接受该物体的额外批次。**这是「接入带来新约束」的最佳案例，面试必讲。**
- URP 材质升级后自定义 Shader 引用丢失；
- xLua 忘记 Generate Code → 运行时找不到方法；
- Android 上 `StreamingAssets` 不能直接 `File.ReadAllBytes`（要 `UnityWebRequest`）——热更最常见的线上事故。

### 7.4 交付物

URP Asset + `OutlineFeature.cs`、`Lua/` 脚本 + `GameApi`、`Docs/w6-report.md`（两张对比表）、改 Lua 生效录屏。

---

## 8. W7｜形态变形 + 增量同步（14h，可砍）

| # | 知识点 | 时长 | 核心内容 | 验收 |
|---|---|---|---|---|
| 7.1 | 形态数据 | 4h | `FormVariant{mesh,colliderSize,interactPoints,function,scaleRange}`；切换 = 换 mesh+碰撞+交互点，**不是改 localScale** | 3 形态正确、交互点跟随 |
| 7.2 | 变形状态机 | 3h | `Idle→Transforming→Idle`；过渡禁交互/碰撞；结束重建索引；可回滚 | 不穿模、不误触 |
| 7.3 | 增量同步（op log） | 5h | `{seq,type,id,pose,form}`；主机分配 seq；客户端缓冲按序；新玩家快照；断线=快照+增量 | 双端一致；断线 3s 重连一致 |
| 7.4 | 复盘 | 2h | 与 W2 的放置数据对比：同步开销/带宽 | 一页数据 |

---

## 9. W8｜系统 UI + 活动 + 收尾（16h，可砍）

| # | 知识点 | 时长 | 核心内容 | 验收 |
|---|---|---|---|---|
| 8.1 | 红点树 | 3h | 路径 key（`Activity/Daily/Claim`）；叶子→父聚合；事件驱动 | 1 帧内聚合正确 |
| 8.2 | 虚拟列表 | 3h | 只建可视区+2 缓冲；滚动回收复用；等高简化 | 500 项滚动 0 GC、无跳变 |
| 8.3 | 背包/任务 | 3h | 数据视图分离；堆叠/排序配置化；任务条件事件驱动；领奖幂等 | 加物品不改 UI 代码 |
| 8.4 | 活动状态机 | 3h | `NotStarted/Running/Claimable/Ended`；**UTC 时间戳**；改表热重载 | 改表即生效、领奖不重复 |
| 8.5 | 收尾 | 4h | 5 分钟演示脚本 + README 数据表 + 全量录屏 | 一条过 |

---

## 10. 验收机制

### 10.1 你每周交四样

1. **代码**：tag/branch（`w5-addressables-input`），commit 按知识点：`feat(w5.1): addressables provider`；**注意：`D:\PetParty\PetParty` 目前还没有 `.git`**，请先 `git init` + 把 W1 基线提交一次（否则 W5 的「零改动」没有 `git diff` 可证）；
2. **`Docs/wN-report.md`**：做了什么 / 3 个关键决定 / 数据 / 没做的；
3. **测试**：纯逻辑必须有 EditMode 测试；
4. **证据**：截图/录屏放 `Docs/media/`。

### 10.2 我验四件事

1. **结构**：分层是否守住（框架层不 `using UnityEngine.UI`、玩法层不直接加载资源）；
2. **正确性**：算法与概念是否正确（不是「能跑」，是「说得出为什么」）；
3. **数据**：帧时间/GC/DrawCall/包体/加载耗时是否与规模匹配；
4. **追问**：3 个问题，答不上算没过。

### 10.3 我明确不做的事

不在编辑器里替你跑场景（无 GUI 自动化）；不替你写业务代码（可给接口签名与伪代码）。

### 10.4 不过的典型信号

- 用 `Physics.Raycast` 拾取家具；
- 撤销存整房间快照；
- 每帧 `new Material` / 每帧字符串拼接；
- 所有 UI 塞一个 Canvas；
- 存档存派生数据；
- **接入后业务层大改**（说明抽象没做对）。

### 10.5 提交模板

```markdown
# W5 交付
## 做了什么
## 三个关键决定（为什么，放弃了什么）
## 对比数据（接入前 → 接入后）
## 没做的 / 已知问题
## 需要确认的
```

---

## 11. 风险与砍单

| 风险 | 应对 |
|---|---|
| 时间被挤占 | 保底 W1–W4；W5 只做 Addressables；W6 只做原理卡 |
| xLua 装不上 | 跳过 6.3，用 `ILogicModule` 替代，不影响验收 |
| Addressables 打包踩坑 | 先在空场景验证「一个 prefab 能远程加载」，再迁业务 |
| URP 迁移后材质全粉 | 先建最小场景验证，再整体迁移；保留内置分支 |
| 范围膨胀 | **永远不加第二个房间** |

**压缩版**：
- **6 周** = W1–W4 + W5（只 Addressables + Input）+ W8（UI/活动）；
- **4 周** = W1–W4（手写核心全做完，面试已可用）；
- **2 周** = W2 的 2.1/2.4/2.5/2.8 + 撤销 + 千件性能。

---

## 12. 附录 A：术语速查

| 术语 | 一句话 |
|---|---|
| AABB / OBB | 轴对齐 / 可旋转包围盒 |
| SAT | 分离轴定理：找到一条轴投影不重叠就不相交 |
| 网格 hash | 空间切格，只比同格物体 |
| 命令模式 | 操作封装成对象，自带 Do/Undo |
| GC Alloc | 每帧新分配的托管内存 |
| DrawCall / SetPass | CPU 提交的绘制命令 / 切换 Shader 的次数 |
| Canvas 重建 | UGUI 改一个元素导致整块网格重生成 |
| overdraw | 同一像素被画多次 |
| catalog | Addressables 的地址→bundle 映射表 |
| Action Map | Input System 里一组动作的集合 |
| SRP Batcher | URP 下按 Shader 变体合批（要求 CBUFFER 一致） |
| Renderer Feature | URP 的 Pass 插入器 |
| wrap 代码 | xLua 生成的静态绑定，避免反射 |
| op log | 只同步操作，不同步世界 |
| 幂等 | 执行多次与一次结果相同 |

---

## 13. 附录 B：自查清单

### W1
- [ ] 5 个 M0「为什么」
- [ ] 四张预告卡（3 行/个）；图与 12 题在 W5/W6 补
- [ ] `FrameProbe` 数字可信

### W2
- [ ] 100 件不穿模
- [ ] 12 组 SAT 用例，1000 次 < 1ms
- [ ] 5 类非法提示不同
- [ ] 查询候选 ≤ 20
- [ ] 取消无脏数据

### W3
- [ ] 200 步撤销一致，内存 < 1MB
- [ ] 存档 < 50KB，v1→v3
- [ ] 坏记录不崩
- [ ] 20 交互点占用正确
- [ ] 走动不抖

### W4
- [ ] 1000 件 ≥ 30fps，DrawCall < 50
- [ ] 稳态 0 GC
- [ ] 三组 UI 对比
- [ ] `IInputSource` 抽象就位

### W5
- [ ] `ResLoader` 零改动切 Addressables
- [ ] Analyze 无 duplicate
- [ ] 远程断网兜底
- [ ] 手柄热插拔、图标切换
- [ ] 两张对比表
- [ ] 两张技术卡（阶段二）≥12/16

### W6
- [ ] URP 无粉材质
- [ ] 描边 Feature 可开关
- [ ] SRP Batcher 前后 SetPass 数据
- [ ] 改 Lua 不重编包
- [ ] Lua 调用开销数据
- [ ] 两张技术卡（阶段二）≥12/16

### W7
- [ ] 3 形态正确
- [ ] 变形不穿模
- [ ] 断线 3s 一致

### W8
- [ ] 红点 1 帧聚合
- [ ] 500 项 0 GC
- [ ] 改表生效、领奖幂等
- [ ] 5 分钟演示一条过

---

*本文件是施工图与验收基线；每周验收后可在文末追加「验收记录」。*
