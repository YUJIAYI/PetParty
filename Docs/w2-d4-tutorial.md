# W2-D4 教程 · 空间索引 + 合法性：格子哈希、候选筛选、错误码与检查链

> 适用：`D:\PetParty\PetParty`（Unity 2022.3.42f1c1，内置管线，Legacy Input）
> 对应验收：`Docs/06-acceptance.md` **2.6 空间索引 / 2.7 合法性**
> 预计工时：**4h**（概念 30min → `SpatialGrid` 1h → `PlacementValidator` 1.5h → 测试 1h）
> 交付口径：当前 **74** 条，新增 **15** 条（`SpatialGridTests` 6 + `PlacementValidatorTests` 9）= **89/89** 全绿（以实际 XML 为准）

---

## 0. 一句话目标

> **在 1000 件家具的房间里，判断「新家具放这里行不行」：先用格子哈希 O(1) 捞出 ≤20 个候选，再用 SAT 确认；按「便宜 → 贵」的顺序返回 6 个错误码之一和不同提示。**

**验收判据（06 原文）**

| 项 | 原文 |
|---|---|
| 2.6 空间索引 | 1000 件下单次查询候选 ≤ 20 |
| 2.7 合法性 | 5 类错误码各有不同提示，可 60 秒内复现 |

> 6 个错误码 = `Ok` + **5 类非法**：`OutOfRoom / Overlap / Blocked / NotOnFloor / NeedWall`。

---

## 1. 开工前 5 分钟检查

| 检查项 | 怎么查 | 不通过会怎样 |
|---|---|---|
| D3 已通过 | 06 的 2.5 是 ☑；测试基线 **74/74** | 没有 `Obb2.Overlaps` 就没法做最后的 SAT |
| `RoomFrame` 约定 | `SizeXZ` 是**全尺寸**、坐标以房间根为原点**居中**（`[-size/2, +size/2]`） | 边界判断会差半间房 |
| `FurnitureDef` 字段 | `SizeX/SizeZ` 全尺寸、`ScaleMin/ScaleMax`、`Placement`（Floor/Wall） | 算 OBB 和规则都要它们 |
| `RoomModel.Changed` | 事件参数是 `RoomChange{Kind, InstanceId, Record}`；`PoseChanged` 里是**变更后**的记录 | 你拿不到旧位姿 → 网格移格时删不掉旧的 |
| 测试基线 | 先跑一次全量确认 **74/74** | 加了 15 条后分不清谁挂 |
| 新文件位置 | 全在 `Assets/Scripts/Placement/`（不依赖配置生成物） | 放 Gameplay 会污染纯逻辑层 |

跑测试命令（同前）：

```powershell
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "D:\PetParty\PetParty" -runTests -testPlatform EditMode `
  -testResults "D:\PetParty\PetParty\Docs\media\editmode-results.xml" `
  -logFile "D:\PetParty\PetParty\Docs\media\unity-test.log"
```

> 别加 `-quit`；跑前退出编辑器，或拷到隔离副本跑（见记忆）。

---

## 2. 先懂这 6 个概念（D4 的全部理论）

### 2.1 为什么需要空间索引

D3 的 `Overlaps` 只回答「**这两个**盒子碰没碰」。但真正的问题是「房间里已有 1000 件，**新来的**这件碰没碰其中任何一件？」——朴素做法是遍历 1000 件：

- 每件都要 `room.TryGet` 取记录、按 def 造 `Obb2`、再 `Overlaps`；
- D3 实测的 0.72ms / 1000 次是**同一对** OBB 的纯计算；真实查询里每个 OBB 都不同，成本是它的数倍；
- 拖动时**每帧**都要问一次 → W4 的「1000 件 ≥30fps」会被这一项吃穿。

**空间索引的思路**：把房间切成网格，每件家具只登记到自己占的格子里。查询时只看「新家具会压到的那几格」里已有的 id —— 这就是**候选集**，数量通常很小（验收要求 ≤20），只对候选做精确 SAT。

> 一句话：**粗筛用格子，精判用 SAT**。格子不能替代 SAT（相邻格的家具未必真的碰到），只能把 SAT 的次数从 1000 降到 ≤20。

### 2.2 格子坐标与「long key」

给定 `cellSize`，把一个点 `(x, z)` 变成格子坐标：

```
cx = floor(x / cellSize)
cz = floor(z / cellSize)
```

**必须 `Mathf.FloorToInt`**（向下取整），不是 `(int)(x / cellSize)`（向零截断）——负坐标时会落进错误的格（D2 的 `SnapToCell` 已经踩过一次）。

一个格子要当 `Dictionary` 的 key。两个 int 直接拼成 string 很慢（R3 每帧字符串），用位打包：

```csharp
long key = ((long)cx << 32) ^ (uint)cz;
```

| 位 | 含义 |
|---|---|
| 高 32 位 | `cx`（可能为负，`long` 的符号位在这里） |
| 低 32 位 | `cz` 转 `uint` 后零扩展（把负数当 2³² 的补码，不会污染高位） |

为什么用 `long` 而不是 `int`：`int` 只有 32 位，塞两个坐标必然碰撞（「重叠」会把不同格子并在一起）。`long` 刚好 64 位 = 2×32。

> `cx=0,cz=0` → key `0`；`cx=1,cz=0` → `0x0000000100000000`；`cx=-1,cz=0` → `0xFFFFFFFF00000000`；`cx=0,cz=-1` → `0x00000000FFFFFFFF`。四个都不同，测试里要验。

### 2.3 `cellSize = 2 × 最大家具`

**为什么是 2 倍？** 两方面的折中：

| cellSize | 插入覆盖的格数 | 每格平均件数 | 一次查询候选数 | 内存/哈希开销 |
|---|---|---|---|---|
| 太小（≈家具大小） | 1~4 格（还行） | 多（挤） | 多 → SAT 次数多 | 多 |
| **2× 最大家具** | 1 件最多跨 2×2 格 | 中 | **可控（≤20 达标的关键）** | 中 |
| 太大 | 少量格 | 很多件/格 | 多 | 少 |

**「最大家具」怎么算？** 我们配置里有缩放档位，所以取**最大可能占地**：

```
maxDim = max over defs of ( max(def.SizeX, def.SizeZ) * def.ScaleMax )
cellSize = 2 * maxDim
```

当前 5 行配置：`wardrobe` 的 `max(1.0, 0.6) * 2.0 = 2.0` 最大 → `cellSize = 4.0`。
这样**任意一件家具（哪怕拉到最大档）在任一方向都不会超过 `cellSize/2`**，最多跨 2 格/轴 → 最多 2×2=4 格。

> 这个「2 倍 + 用 ScaleMax」是**要写进 report 的约定**。如果你只用基础尺寸（不算 ScaleMax），`cellSize=2.0`，也是合法选择，但要知道每格会更密、候选数会上升。

### 2.4 插入覆盖「bbox 所有格」，查询也要「覆盖 bbox 所有格」

矩形是斜的，但格子对齐世界轴。所以先算 OBB 在 X/Z 两轴上的 **AABB 半径**（就是 D3 的 `ProjectRadius`）：

```
rx = obb.ProjectRadius(Vector2.right)     // (1,0)
rz = obb.ProjectRadius(Vector2.up)        // (0,1) = Z 方向
minX = obb.Center.x - rx;  maxX = obb.Center.x + rx
minZ = obb.Center.y - rz;  maxZ = obb.Center.y + rz
cx from FloorToInt(minX / cellSize) to FloorToInt(maxX / cellSize)
cz from FloorToInt(minZ / cellSize) to FloorToInt(maxZ / cellSize)
```

- **插入**：`for cz.. for cx..` 把 `instanceId` 加进每个格子的 `List<int>`。
- **查询**：用同一套 `CellRange(obb)` 遍历格子，把每个桶里的 id 加入结果；**不同格子里同一个 id 只出现一次（去重）**——一个跨 4 格的大件会被查到 4 次，但结果只能有 1 条。
- **移除**：必须按**旧 OBB** 算格子再删；新 OBB 算出来的是另一组格子。移除时把 id 从每个桶里 `List.Remove` 掉。

> 同一套 `CellRange` 必须同时服务 insert / query / remove，否则「插进 A 格、从 B 格删」就会留鬼影（这是 D4 最容易漏的 bug）。

### 2.5 6 个错误码 + 「便宜 → 贵」检查链

| 枚举 | 含义 | 命中条件 | 大概代价 |
|---|---|---|---|
| `Ok` | 可以放置 | 所有检查通过 | — |
| `OutOfRoom` | 超出房间 | OBB 的 **AABB 半径**超出房间矩形（`|center.x| + rx > size.x/2` 或 z 方向） | 2 次 `ProjectRadius` |
| `NotOnFloor` | 地面家具却被放到墙面/无表面 | `def.Placement == Floor && surface != Floor` | 枚举比较 |
| `NeedWall` | 墙面家具却没放到墙面 | `def.Placement == Wall && surface != Wall` | 枚举比较 |
| `Blocked` | 被不可占用区挡住 | OBB 与 `blockers` 里任一个 OBB 相交 | blocker 数量次 `Overlaps` |
| `Overlap` | 与已有家具重叠 | 空间索引候选里任一件与目标 OBB 相交 | 1 次格子查询 + ≤20 次 `Overlaps` |

**检查顺序固定如下（便宜 → 贵，命中即返回）：**

```
1. OutOfRoom        ← 边界（最便宜，OBB 出界后面不用看）
2. NotOnFloor / NeedWall  ← 规则（枚举比较）
3. Blocked          ← 规则（静态阻挡物，数量很少）
4. Overlap          ← 粗筛（SpatialGrid）→ 精判（Obb2.Overlaps）
5. Ok
```

**为什么这个顺序**：越便宜、越「致命」的检查放前面；`Overlap` 最贵（哈希 + SAT），放最后；而且 `OutOfRoom` 失败时根本不用查网格。这就是验收里的「检查链 便宜→贵（边界→规则→粗筛→SAT）」。

### 2.6 `NotOnFloor` / `NeedWall` 的「表面」从哪来（必须自己定义）

D2 的 `GroundPicker` 只与**地面平面**求交，所以它只能告诉你「落点在地面」。但规则要区分地面/墙面。为了让 D4 可独立测试，定义一个输入枚举：

```csharp
public enum PlacementSurface { None, Floor, Wall }
```

- `PlacementSurface.Floor`：落点在地面上（D2 拾取的结果）；
- `PlacementSurface.Wall`：落点在墙面上（W2 还没有墙面拾取，D4 只在测试里用）；
- `PlacementSurface.None`：射线没打到任何有效表面（例如 `TryPick` 失败）。

规则：

```
def.Placement == Floor 且 surface == Floor  → 合法
def.Placement == Wall  且 surface == Wall   → 合法
其余组合 → NotOnFloor 或 NeedWall（哪个取决于 def.Placement）
```

> **注意后果**：D2 Previewer 接入 `PlacementSurface.Floor` 之后，**墙面家具（1003 painting）永远会红（NeedWall）**，因为 W2 还没有墙面拾取。这是预期的，别为了让它变绿把 surface 写死成 `def.Placement`。墙面放置属于后续（D5/W3 之后可按需补）。

### 2.7 `Blocked` 到底是什么（本教程的约定）

`Blocked` 不是 `Overlap`（后者是「已有家具」）。本教程把它定义为：

> **与 `blockers` 列表里的「不可占用区」OBB 相交**（门口、固定立柱、预留通道等）。

- 这些区域不是 `RoomModel` 里的家具，不参与存档；
- D4 用构造参数传进来（`IEnumerable<Obb2> blockers`），测试里塞一个就能复现；
- W3 的 `InteractPoint{occupiedBy}` 接入后，`Blocked` 可以扩展成「交互点被占用等其它来源」，**接口不变**（还是返回错误码）。

> **不要在 D4 里把 Blocked 和 Overlap 合并**。验收的「5 类非法各有不同提示」要求这两个码有不同文案、不同触发路径。

---

## 3. 目录与文件清单

```
Assets/Scripts/Placement/
    SpatialGrid.cs             ← 新增：格子哈希，Insert/Remove/QueryCandidates
    PlacementValidator.cs      ← 新增：PlacementError / PlacementSurface / PlacementHints + 检查链

Assets/Tests/EditMode/
    SpatialGridTests.cs        ← 新增：6 条
    PlacementValidatorTests.cs ← 新增：9 条

Assets/GamePlay/
    PlacementPreviewer.cs      ← 改：valid 从 RoomFrame.Contains 换成 validator
    RoomBootstrap.cs           ← 不改（validator 在 Previewer.Setup 里 new，或由 Setup 传入）
```

> 全部新代码放 `PetParty.Scripts`（`Scripts/Placement/`）——不碰配置生成物，EditMode 可直接测。
> `PlacementPreviewer` 在 `Gameplay`（它同时看到 `Scripts` 和 `Config.Generated`）——`SpatialGrid`/`PlacementValidator` 属于纯逻辑，留在 `Scripts`。

---

## 4. 文件 1：`SpatialGrid` 签名（照抄）

```csharp
namespace PetParty.Placement
{
    /// <summary>房间 XZ 的均匀格子哈希：insert/remove/query 候选（粗筛），不负责 SAT。</summary>
    public sealed class SpatialGrid
    {
        public SpatialGrid(float cellSize);          // cellSize <= 0 抛异常
        public float CellSize { get; }

        /// <summary>格子坐标 → 打包 key：((long)cx << 32) ^ (uint)cz。</summary>
        public static long CellKey(int cx, int cz);

        public void Insert(int instanceId, Obb2 obb);
        public void Remove(int instanceId, Obb2 obb);

        /// <summary>清空 results 后填入覆盖格里的全部 id（去重），返回数量。</summary>
        public int QueryCandidates(Obb2 obb, List<int> results);

        /// <summary>当前有登记的格子数（诊断/测试用，可省）。</summary>
        public int OccupiedCellCount { get; }
    }
}
```

### 4.1 实现要点（六个）

1. **只做粗筛**：返回的候选包含「其实没碰到」的家具——这是正常的，交回 `Obb2.Overlaps` 精确判。
2. **`HashSet<int>` 去重**：`QueryCandidates` 开场 `_seen.Clear()`，每加一个 id 先查 `_seen.Add(id)`；复用 `_seen` 字段，不要在查询里 `new`。
3. **`results` 由方法 `Clear()`**：调用方传一个复用的 `List<int>`（Validator 里有一个 `_candidates`），别每次查询 `new List<int>()`。
4. **`CellRange` 抽成一个私有/静态 helper**，insert/query/remove **共用**：
   ```
   rx = obb.ProjectRadius(Vector2.right)
   rz = obb.ProjectRadius(Vector2.up)
   minCx = FloorToInt((center.x - rx) / cellSize)
   maxCx = FloorToInt((center.x + rx) / cellSize)
   ... 同理 cz
   ```
5. **Remove 按传入的旧 OBB 删**：把 id 从每个桶的 List 里 `Remove(id)`；如果桶空了，可以删掉整个格 key（省内存），也可以留着空列表——留空更简单但查询会碰到空表，注意判空。
6. **没有「查询点」接口**：查询的是一个 `Obb2`（新家具的占地），不是鼠标点——因为要覆盖目标家具会压到的**所有格**。

![GetRange：OBB → AABB → 格子范围](media/w2-d4-getrange.png)

> 图：`GetRange` 的完整几何链路。蓝色是旋转的 OBB，橙色虚线是它轴对齐的 AABB（`+rx / +rz` 来自 `ProjectRadius(right/up)`）；把 AABB 的 `min/max` 除以 `cellSize` 再**向下取整**，得到 `x0..x1` × `z0..z1` 的闭区间；图中实例的 4 个橙色格 `(0,-1)(1,-1)(0,0)(1,0)` 就是 `Insert / Query / Remove` 要遍历的全部格子。
> 注意 `minZ = -0.233` 时 `floor(-0.233/2) = floor(-0.1165) = -1`——这就是必须用 `FloorToInt`、不能用 `(int)` 截断的原因。

### 4.2 伪代码

```
Insert(id, obb):
    for cz in minCz..maxCz:
        for cx in minCx..maxCx:
            key = CellKey(cx, cz)
            if !_buckets.TryGetValue(key, out list): list = new List<int>(); _buckets[key] = list
            list.Add(id)

QueryCandidates(obb, results):
    results.Clear(); _seen.Clear()
    for cz.. for cx..:
        if _buckets.TryGetValue(key, out list):
            foreach id in list:
                if _seen.Add(id): results.Add(id)
    return results.Count

Remove(id, obb):
    for cz.. for cx..:
        if _buckets.TryGetValue(key, out list): list.Remove(id)
```

---

## 5. 文件 2：`PlacementValidator` 签名（照抄）

```csharp
namespace PetParty.Placement
{
    public enum PlacementError
    {
        Ok = 0,
        OutOfRoom,     // OBB 超出房间
        Overlap,       // 与已有家具重叠
        Blocked,       // 与不可占用区（blocker）相交
        NotOnFloor,    // 地面家具但落点不在底面
        NeedWall       // 墙面家具但落点不在墙面
    }

    public enum PlacementSurface { None, Floor, Wall }

    public static class PlacementHints
    {
        /// <summary>每个错误码一句不同的人话；Ok 返回空串或「可以放置」。</summary>
        public static string Describe(PlacementError error);
    }

    /// <summary>检查链：OutOfRoom → 规则(NotOnFloor/NeedWall) → Blocked → 粗筛+SAT(Overlap) → Ok。</summary>
    public sealed class PlacementValidator : IDisposable
    {
        public PlacementValidator(RoomFrame frame, RoomModel room, IEnumerable<Obb2> blockers = null);

        /// <summary>ignoreInstanceId != 0 时忽略该已有家具（D5 拖动自身时用）。</summary>
        public PlacementError Validate(FurnitureDef def, Pose2 pose, PlacementSurface surface, int ignoreInstanceId = 0);

        public void Dispose();   // 退订 RoomModel.Changed
    }
}
```

### 5.1 构造与 `RoomModel` 同步（最容易写错的一段）

`PlacementValidator` 在构造时：

1. 算 `cellSize`：`2 × max over room.Defs.All of (max(SizeX,SizeZ) * ScaleMax)`；
2. `new SpatialGrid(cellSize)`；
3. 把 `room.Records` 里已有家具逐个转成 `Obb2` 插进网格，同时存进 `Dictionary<int, Obb2> _obbs`；
4. 订阅 `room.Changed` + 实现 `IDisposable` 退订。

事件更新规则（**`PoseChanged` 的 `Record` 是新位姿，旧位姿只能从你自己缓存里拿**）：

| `RoomChange.Kind` | 网格操作 | `_obbs` 缓存 |
|---|---|---|
| `Added` | `Insert(id, 新 OBB)` | `_obbs[id] = 新 OBB` |
| `Removed` | `Remove(id, _obbs[id])`（用旧 OBB） | 删除 key |
| `PoseChanged` | `Remove(id, _obbs[id])` 再 `Insert(id, 新 OBB)` | `_obbs[id] = 新 OBB` |

没有 `_obbs` 缓存的话，`PoseChanged` 时你用新位姿算出的格子去删，**旧的格子永远删不掉**，网格里留下鬼影 → 以后在原地放东西永远判 `Overlap`。

### 5.2 校验链（伪代码）

```
Validate(def, pose, surface, ignoreId = 0):
    scale  = PlacementMath.ScaleFactor(pose.ScaleIndex, def.ScaleMin, def.ScaleMax)
    obb    = Obb2.FromFurniture(def, pose, scale)

    // 1) 边界：用 OBB 的 AABB 半径，不是只看中心
    rx = obb.ProjectRadius(Vector2.right); rz = obb.ProjectRadius(Vector2.up);
    if |obb.Center.x| + rx > frame.SizeXZ.x * 0.5f + eps  return OutOfRoom
    if |obb.Center.y| + rz > frame.SizeXZ.y * 0.5f + eps  return OutOfRoom

    // 2) 规则
    if def.Placement == Floor && surface != Floor  return NotOnFloor
    if def.Placement == Wall  && surface != Wall   return NeedWall

    // 3) 阻挡区
    foreach b in _blockers: if obb.Overlaps(b) return Blocked

    // 4) 粗筛 + 精判
    _grid.QueryCandidates(obb, _candidates)
    foreach id in _candidates:
        if id == ignoreId: continue
        if !room.TryGet(id, out rec): continue
        if !room.Defs.TryGet(rec.DefId, out existingDef): continue   // 防御
        oldScale = PlacementMath.ScaleFactor(rec.Pose.ScaleIndex, existingDef.ScaleMin, existingDef.ScaleMax)
        otherObb = Obb2.FromFurniture(existingDef, rec.Pose, oldScale)
        if obb.Overlaps(otherObb): return Overlap

    return Ok
```

**几个坑**：

- `Vector2.up` 在本项目 2D 约定里代表 **(0,1) = Z**；不要因此去减高度。
- 边界判断用 `ProjectRadius` 而不是 `Abs(center)+half`：旋转后的宽会膨胀（D3 的结论），只看中心/原始半长会把斜放的家具放到墙外。
- `eps` 同样用 `1e-5f`，和 `Obb2.Overlaps` 的相切约定一致。**相切**：已有家具与新家具贴边 → `Overlaps` 返回 false → 校验继续 → `Ok`（允许）。
- `ignoreId` 现在只是给 D5 留的钩子，D4 测试里可以传 0。

### 5.3 `PlacementHints`：5 类非法要有 5 句不同的话

```csharp
public static string Describe(PlacementError e) => e switch
{
    PlacementError.Ok          => "可以放置",
    PlacementError.OutOfRoom   => "超出房间范围",
    PlacementError.Overlap     => "会和已有家具重叠",
    PlacementError.Blocked     => "这里被挡住了",
    PlacementError.NotOnFloor  => "只能放在地面上",
    PlacementError.NeedWall    => "需要挂在墙上",
    _                          => "未知错误"
};
```

> 这些字符串是 W4 提示 UI 的数据源。D4 先保证**非 Ok 的 5 句两两不同且非空**，用测试钉住；不要在这里写含拼串/每帧调用的逻辑（R3）。

---

## 6. 接到 `PlacementPreviewer`（把 D2 的「在范围内」换成检查链）

D2 现在是：

```csharp
bool valid = _roomFrame.Contains(snapped);
```

D4 之后改成：

```csharp
// 字段：private PlacementValidator _validator;
// Setup 里：
_validator = new PlacementValidator(_roomFrame, room);   // blockers 可为空

// Update 里：
float factor = PlacementMath.ScaleFactor(_scaleIndex, _currentDef.ScaleMin, _currentDef.ScaleMax);
Pose2 pose = new Pose2(snapped.x, snapped.y, _rotDeg, _scaleIndex);

PlacementError error = _validator.Validate(_currentDef, pose, PlacementSurface.Floor);
bool valid = error == PlacementError.Ok;
_ghostView.SetPose(pose, factor, valid);

if (error != _lastError)          // 只在变化时打一条，不要每帧刷
{
    _lastError = error;
    Log.I("Placement", PlacementHints.Describe(error));
}
```

- `OnDestroy` 里调 `_validator.Dispose()`（退订事件）；
- D2 的 `_roomFrame.Contains` 可以保留（它现在是「边界」的简化版），但**校验的唯一入口应是 Validator**，别两处各判各的；
- 墙面家具（painting）在 W2 会一直 `NeedWall`（红），这是 §2.6 说的预期行为；
- `Blockers` 在 Previewer 里默认空；要在 Play 里看 `Blocked` 可临时在 Setup 里传一个 blocker（验收后删）。

---

## 7. 测试：6 + 9 = 15 条

### 7.1 `SpatialGridTests`（6 条）

公共夹具：`new SpatialGrid(4f)`（与 §2.3 当前配置一致），必要时 `new Obb2(center, half, 0f)`。

| # | 用例 | 断什么 |
|---|---|---|
| 1 | `CellKey_DistinctForDifferentCells` | 用 `CellKey` 断言四个格子（含负数）两两不同；可直接断言 `CellKey(1,0) == ((long)1<<32)`、`CellKey(0,-1) == 0xFFFFFFFFL` |
| 2 | `Insert_ThenQuery_FindsItem` | 插一个 id，查询覆盖它的 OBB，results 含该 id |
| 3 | `Query_ItemSpanningMultipleCells_IsDeduplicated` | 放一个跨 2×2 格的大件，查询覆盖全部 4 格 → 结果里该 id **只出现一次** |
| 4 | `Remove_FromAllCells_NoLongerFound` | 大件插入后 `Remove(id, obb)`，查询覆盖原区域 → 0 条 |
| 5 | `Query_NegativeCells_Works` | 在负坐标区域（如 (-9,-7) 附近）插入/查询正常（防 `(int)` 截断） |
| 6 | `Query_1000Items_CandidatesAtMost20` | 见下 |

**第 6 条的具体构造（照做，否则数不对）**：

- `cellSize = 4`（§2.3 的当前配置；`max(1.0,0.6)*2*2 = 4`）；
- 1000 件：`half = (0.25, 0.25)`、`angle = 0`，中心放在奇整数格点：`x = 2i+1, z = 2j+1`，`i=0..39`（40 列）、`j=0..24`（25 行）→ 1000 件；
  - 每 4×4 格里有 2×2=4 件；每个盒子 bbox 不跨格；
- 查询盒子：`half = (0.5, 0.25)`（1×0.5 大小，接近典型家具），在多个位置查询（例如遍历 100 个位置，包含边界/负坐标）；
- 断言：**每一次 `QueryCandidates` 返回的 count ≤ 20**（理论上界 16）。
- `SpatialGrid` 测试是纯几何，不依赖 `RoomFrame`/房间尺寸；1000 个 OBB 直接 `Insert` 即可。但**必须遵守上面的格点/尺寸**，否则每格件数变多就过不了——这也说明为什么 `cellSize` 与分布要一起写清楚。

### 7.2 `PlacementValidatorTests`（9 条）

公共夹具（EditMode 里可以 `new GameObject("[Room]")`，记得 TearDown `DestroyImmediate`）：

```
root = new GameObject("[Room]").transform
frame = new RoomFrame(root, 0f, 0.5f, new Vector2(10, 10))
room  = new RoomModel(fakeDefSource)     // fake 源同 D1：Floor 件 1.0×0.5；Wall 件 0.6×0.1
validator = new PlacementValidator(frame, room)
```

| # | 用例 | 场景 / 断言 |
|---|---|---|
| 1 | `Validate_Ok_InsideAndFree` | Floor 件放 (0,0)、`surface=Floor`、房间空 → `Ok` |
| 2 | `Validate_OutOfRoom_UsesObbExtent` | 1×0.5 的 Floor 件旋转 45°、中心 (4.5, 0)，房间 10×10（半 5）：中心在内但 `4.5+0.53>5` → `OutOfRoom`（证明用了 OBB 半径而不是只看中心） |
| 3 | `Validate_NotOnFloor_WhenFloorDefOnWallSurface` | Floor 件 + `surface=Wall` → `NotOnFloor` |
| 4 | `Validate_NeedWall_WhenWallDefOnFloorSurface` | Wall 件 + `surface=Floor` → `NeedWall` |
| 5 | `Validate_Blocked_WhenBlockerOverlaps` | 构造 validator 时传 blocker `new Obb2((0,0),(1,1),0)`，Floor 件放 (0,0) → `Blocked` |
| 6 | `Validate_Overlap_WithExistingFurniture` | 已有一件在 (0,0)（先 `room.Add`，事件已同步），新件放 (0.2,0) → `Overlap` |
| 7 | `Validate_Touching_IsOk` | 已有 1×0.5 在 (0,0)，新件同尺寸放 (1.0,0)（贴边）→ `Ok`（与 D3 相切约定一致） |
| 8 | `ErrorMessages_FiveKinds_Distinct` | 5 个非 `Ok` 错误码的 `PlacementHints.Describe` 全部非空、两两不相等 |
| 9 | `SyncsGrid_WithRoomModelChanges` | 加一件在 A → A 处 `Overlap`；`SetPose` 移到 B → A 处 `Ok`、B 处 `Overlap`；`Remove` → B 处 `Ok`（抓 `_obbs` 缓存/事件同步） |

> 第 9 条是 D4 的「隐藏考点」：不写它，事件同步的 bug 要等 D5 拖动时才会暴露。

---

## 8. 跑测试与判读

1. 全量应到 **`total="89" passed="89" failed="0"`**（74 + 6 + 9）。
2. 重点看：

| 现象 | 原因 | 处理 |
|---|---|---|
| 1000 件那条候选 >20 | 格子/分布与 §7.1 不符；或 insert 没覆盖 bbox 所有格；或 `CellRange` 用了 `(int)` 截断 | 先断言四个角点；用 `FloorToInt`；按 §7.1 的奇整数格点摆 |
| 大件只查到 1 次/漏查 | 插入只写了中心格 | insert 要遍历 range 的所有格 |
| 同 id 出现多次 | 没去重 | 复用 `HashSet<int>` |
| `PoseChanged` 后旧位置还判 Overlap | 没缓存旧 OBB / 没退订 | `_obbs` + Remove(old) + Insert(new) |
| `OutOfRoom` 没触发（旋转件） | 只判了中心/原始半长 | 用 `ProjectRadius(Vector2.right/up)` |
| 5 条提示有重复 | 文案复用 | 用 §5.3 的 switch，一条一个文案 |
| 测试数不对 | 用例没被编译进来 | 看 Tests 程序集/文件目录；Asmdef 已引用 Scripts |

---

## 9. 验收对照与证据

### 9.1 2.6 / 2.7 怎么满足

| 06 项 | 通过标准 | 这一天怎么满足 |
|---|---|---|
| **2.6 空间索引** | 1000 件下单次查询候选 ≤ 20 | `SpatialGridTests.Query_1000Items_CandidatesAtMost20`（按 §7.1 构造，理论上界 16）+ 键值/去重/移除测试 |
| **2.7 合法性** | 5 类错误码各有不同提示，可 60 秒内复现 | 检查链 4 条 + `Ok`；`PlacementValidatorTests` 覆盖 5 类非法；`ErrorMessages_FiveKinds_Distinct` 钉住文案；Previewer 接入后移动幽灵即可看到红/绿与 `Log.I` 提示 |

### 9.2 证据（`Docs/media/`）

| 文件 | 内容 |
|---|---|
| `w2-d4-acceptance.xml` | 全量 EditMode 结果（89/89） |
| `w2-d4-evidence.md` | 环境、源码指纹、候选数统计、5 类错误码与消息、检查链顺序 |

> 不要求手拍录屏；5 类提示的证据来自测试输出/日志与（可选）`PlacementPreviewer` 的 `Log.I`。**60 秒复现方式**：在 `PlacementValidatorTests` 里跑全部 9 条，或在 Play 里依次拖到五个非法位置/用临时 blocker 触发 `Blocked`（`Log.I` 会打印不同文案）。

---

## 10. 常见坑（按「症状 → 原因」）

| 症状 | 原因 | 处理 |
|---|---|---|
| 候选中同 id 重复 | 多格 bucket 各存了一次，没去重 | `HashSet<int>` 复用；查询清空 |
| 负坐标查不到 | `(int)(x/cellSize)` 向零截断 | 全部 `Mathf.FloorToInt` |
| 房间边界命中错 | 用中心点判边界 / 忽略旋转 | `ProjectRadius(right/up)` + 半房间尺寸 |
| 大件漏插格 | 只用 center 算一格 | 插入遍历 CellRange 全格 |
| 移格后旧位置还 Overlap | `PoseChanged` 的 Record 是新值，删旧格用了新 OBB | 缓存 `_obbs[id]` 旧 OBB |
| Dispose 后还在收事件 | 没退订 | `IDisposable` + `room.Changed -=` |
| `Blocked` 和 `Overlap` 混在一起 | blocker 当家具放进 RoomModel / 检查次序 | blocker 是独立参数；先 Blocked 后 Overlap |
| 墙面家具永远红 | D2 picker 只有地面平面，surface=Floor | 预期行为（§2.6），不是 bug |
| 每帧 `new List<int>` | 在 Validate 里新建候选表 | 字段复用 `_candidates`，`QueryCandidates` 负责 Clear |
| 扫描 1000 件 | 忘了用网格，直接遍历 `room.Records` | 只遍历 `_candidates` |

---

## 11. 自查清单（交之前逐条打勾）

- [ ] `SpatialGrid`：`CellKey` 用 `((long)cx << 32) ^ (uint)cz`；`FloorToInt`；insert/query/remove 共用 `CellRange`
- [ ] 查询去重、`results.Clear()`；无每帧 new
- [ ] 1000 件候选 ≤20（按 §7.1 构造，记录实测最大值）
- [ ] `cellSize = 2 × max(SizeX,SizeZ)×ScaleMax`（当前 4.0），写进 report
- [ ] 6 个错误码枚举齐全；检查顺序 边界→规则→Blocked→粗筛→SAT
- [ ] `Blocked` 用独立 blockers OBB 列表，不混入 RoomModel
- [ ] `NotOnFloor/NeedWall` 用 `PlacementSurface` 判，D2 picker 只传 Floor
- [ ] Validator 订阅 `RoomModel.Changed`、缓存 `_obbs`、`Dispose` 退订
- [ ] 5 条错误文案非空且两两不同（测试）
- [ ] Previewer 接入 Validator（含 OnDestroy Dispose）
- [ ] 全量 **89/89**；`w2-d4-acceptance.xml` + `w2-d4-evidence.md` 放 `Docs/media/`
- [ ] `w2-report.md` 追加 D4 小节（关键决定里写 `cellSize` 约定与 `Blocked` 定义）

---

## 12. 卡住了怎么分诊

| 症状 | 先看 | 大概率原因 |
|---|---|---|
| 编译错：`SpatialGrid` 找不到 | §3 | 文件不在 `Assets/Scripts/Placement/` |
| 1000 件候选超标 | §7.1 | 格子大小/件分布不符，或插入没覆盖整格 |
| 候选数正常但 `Overlap` 判错 | §5.2 | 现有 OBB 的 scale 用错；或新 OBB 方向错了（回 D3） |
| 边界总判 `OutOfRoom` | §5.2 | 房间尺寸用了半尺寸又乘 0.5；或 `Vector2.up` 当成高度 |
| `Blocked` 永远不触发 | §2.7 | 构造 validator 时忘了传 blockers，或 blocker 的 OBB 放错位置 |
| `NeedWall` 在 Play 里挡你调动作 | §2.6 | 正常；测试用 `surface=Wall`，Play 里用 Floor 件调试 |
| 移家具后幽灵永远红 | §5.1 | 网格里有鬼影/`_obbs` 没更新/事件没退订 |
| 测试数还是 74 | — | 文件没在 Tests 程序集或没被编译；看 Console |

---

## 附录 A：参考实现（**先自己写，卡住 30 分钟再看**）

<details>
<summary>展开看关键代码</summary>

```csharp
// SpatialGrid.cs 核心
public sealed class SpatialGrid
{
    readonly float _cellSize;
    readonly Dictionary<long, List<int>> _buckets = new Dictionary<long, List<int>>();
    readonly HashSet<int> _seen = new HashSet<int>();

    public SpatialGrid(float cellSize)
    {
        if (cellSize <= 0f) throw new ArgumentOutOfRangeException(nameof(cellSize));
        _cellSize = cellSize;
    }

    public float CellSize => _cellSize;

    public static long CellKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

    public void Insert(int id, Obb2 obb)
    {
        GetRange(obb, out int x0, out int x1, out int z0, out int z1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            long key = CellKey(cx, cz);
            if (!_buckets.TryGetValue(key, out var list))
            {
                list = new List<int>();
                _buckets[key] = list;
            }
            list.Add(id);
        }
    }

    public void Remove(int id, Obb2 obb)
    {
        GetRange(obb, out int x0, out int x1, out int z0, out int z1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
            if (_buckets.TryGetValue(CellKey(cx, cz), out var list))
                list.Remove(id);
    }

    public int QueryCandidates(Obb2 obb, List<int> results)
    {
        results.Clear();
        _seen.Clear();
        GetRange(obb, out int x0, out int x1, out int z0, out int z1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            if (!_buckets.TryGetValue(CellKey(cx, cz), out var list)) continue;
            foreach (int id in list)
                if (_seen.Add(id)) results.Add(id);
        }
        return results.Count;
    }

    void GetRange(Obb2 obb, out int x0, out int x1, out int z0, out int z1)
    {
        float rx = obb.ProjectRadius(Vector2.right);
        float rz = obb.ProjectRadius(Vector2.up);
        x0 = Mathf.FloorToInt((obb.Center.x - rx) / _cellSize);
        x1 = Mathf.FloorToInt((obb.Center.x + rx) / _cellSize);
        z0 = Mathf.FloorToInt((obb.Center.y - rz) / _cellSize);
        z1 = Mathf.FloorToInt((obb.Center.y + rz) / _cellSize);
    }
}
```

```csharp
// PlacementValidator 的同步部分（示意）
public PlacementValidator(RoomFrame frame, RoomModel room, IEnumerable<Obb2> blockers = null)
{
    _frame = frame; _room = room;
    _blockers = blockers == null ? new List<Obb2>() : new List<Obb2>(blockers);

    float maxDim = 0f;
    foreach (var d in room.Defs.All)
        maxDim = Mathf.Max(maxDim, Mathf.Max(d.SizeX, d.SizeZ) * d.ScaleMax);
    _grid = new SpatialGrid(Mathf.Max(maxDim * 2f, 0.01f));

    foreach (var pair in room.Records) AddToGrid(pair.Key, pair.Value);
    room.Changed += OnRoomChanged;
}

void OnRoomChanged(RoomChange change)
{
    switch (change.Kind)
    {
        case RoomChangeKind.Added:
        case RoomChangeKind.PoseChanged:
            if (_obbs.TryGetValue(change.InstanceId, out var oldObb))
                _grid.Remove(change.InstanceId, oldObb);
            if (ToObb(change.Record, out var obb))
            {
                _obbs[change.InstanceId] = obb;
                _grid.Insert(change.InstanceId, obb);
            }
            break;
        case RoomChangeKind.Removed:
            if (_obbs.TryGetValue(change.InstanceId, out var removedObb))
                _grid.Remove(change.InstanceId, removedObb);
            _obbs.Remove(change.InstanceId);
            break;
    }
}

public void Dispose() => _room.Changed -= OnRoomChanged;
```

</details>

---

## 附录 B：这一天的 4 个面试问题

1. **为什么不用遍历 1000 件做 SAT？** → O(n) 的 1000 次 SAT 每帧都跑；格子哈希把候选降到 ≤20，粗筛用格子、精判用 SAT。
2. **key 为什么用 `long` 打包两个 int？** → 高 32 位 cx、低 32 位 cz（负数 `(uint)` 零扩展），避免 int 只有 32 位导致的碰撞；负坐标必须 `FloorToInt`。
3. **`PoseChanged` 时为什么需要缓存旧 OBB？** → 事件只带变更后的记录；不存旧 OBB 就不知道要从哪些格子里移除，会留鬼影。
4. **为什么 `Blocked` 不放在 `Overlap` 里判？** → blocker 不是 RoomModel 里的家具（不存档、不参与 SAT 候选）；两种非法分开返回不同错误码和提示，检查链里 `Blocked` 更便宜、在 SAT 之前。

---

*本文件是 W2-D4 的施工图。卡住先看 §12 分诊表，再翻附录 A。*
