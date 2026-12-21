# W2-D4 验收证据（机器生成，非截图）

> 对应 06 **2.6 空间索引 / 2.7 合法性**。
> 按你的要求，本轮不要求你补测试用例：行为验证用隔离副本里的 7 条验收探针完成（不入库）。

## 0. 环境与快照

| 项 | 值 |
|---|---|
| Unity | 2022.3.42f1c1，`-batchmode -nographics`，EditMode |
| 运行方式 | 隔离副本 `D:\PetParty\_acceptance_d4b`（不碰在用工程） |
| 快照时间 | 2026-12-21 19:14 |
| 源码指纹（SHA256 前 12） | `SpatialGrid.cs EA29290281BA` / `PlacementValidator.cs 4C8CBEBEAF1B` / `PlacementPreviewer.cs 99B98AA7F3B7` |

## 1. 测试结果

`Docs/media/w2-d4-acceptance.xml`：

```
total="83" passed="83" failed="0"
```

| 组成 | 条数 | 结果 |
|---|---|---|
| 仓库套件（W1/W2-D1~D3 的 74 条 + SpatialGridTests 2 条） | 76 | 76/76 |
| 验收探针 `D4AcceptanceProbe` | 7 | 7/7 |

> 仓库里的 `PlacementValidatorTests` 仍是空类；`SpatialGridTests` 只有 `CellKey_DistinctForDifferentCells`、`Insert_ThenQuery_FindsItem` 两条（空壳方法已被删，避免假绿）。**2.6/2.7 的行为判定由下列探针给出。**

## 2. 探针证明了什么

| 探针 | 对应 | 断言 / 输出 |
|---|---|---|
| `P01_CellKey_PacksTwoInts_AndDistinguishesNegatives` | 2.6 | `CellKey(0,0)=0`、`(0,1)=1`、`(1,0)=1<<32`；7 个含负数的 key 两两不同 |
| `P02_Grid_InsertQueryRemove_AndDedupe` | 2.6 | 跨 2×2 格的大件查询结果**去重为 1 条**；`Remove` 后查不到；负坐标格子可查 |
| `P03_Grid_1000Items_CandidatesAtMost20` | **2.6** | 1000 件（cellSize=4，40×25 奇整数格点），300 次随机查询：**maxCandidates = 16**，avg = 4.18（≤20） |
| `P04_Validate_CoreCases` | 2.7 | `Ok`；**负方向出界**判 `OutOfRoom`；地面件放墙面=`NotOnFloor`；墙面件放地面=`NeedWall` |
| `P05_Validate_Blocked_Overlap_Touching_AndHints` | 2.7 | `Overlap`、`Blocked`、恰好贴边=`Ok`、`ignoreInstanceId` 忽略自身；5 条提示全部非空且两两不同 |
| `P06_Validate_SeedingAndEventSync` | 2.7 | 构造时已有家具 → 进网格；`Add` 后占用；`PoseChanged` 旧位置释放/新位置占用；**连续移动两次**仍正确（抓 `_oldObb` 缓存）；`Remove` 后释放 |
| `P07_Validate_CheckOrder_AndRotatedOutOfRoom` | 2.7 | 规则 `NotOnFloor` 先于 `Blocked`；边界 `OutOfRoom` 先于规则；旋转 45° 的 OBB 用 `ProjectRadius` 判边界 |

5 条提示（日志里的中文因控制台编码显示乱码，源码与断言为准）：

| 错误码 | `PlacementHints.Describe` |
|---|---|
| `OutOfRoom` | OBB 超出房间 |
| `Overlap` | 与已有家具重叠 |
| `Blocked` | 与不可占用区（blocker）相交 |
| `NotOnFloor` | 地面家具但落点不在底面 |
| `NeedWall` | 墙面家具但落点不在墙面 |

检查链顺序（`PlacementValidator.Validate`）：`OutOfRoom` → `NotOnFloor/NeedWall` → `Blocked`（blockers）→ `_spatialGrid.QueryCandidates` → `Obb2.Overlaps`（`Overlap`）→ `Ok`。

`GetCellSize()` = `2 × max over defs of (max(SizeX,SizeZ) × ScaleMax)`（当前 5 行配置 → 4.0），与教程 §2.3 一致。

## 3. 非阻塞残留（不判）

- `PlacementValidator.cs` 顶部 `using System.Linq;` 已不用，可删；
- `OnChangedRoomRecord` 的 `Added/PoseChanged` 分支里 `GetObb2` 调用了两次（一次用于 Insert、一次写入 `_oldObb`），可只算一次；
- `SpatialGrid` 的 Remove 现在会删空桶（已修）；`PlacementPreviewer` 的 `_lastError` 日志节流逻辑仍可优化（不影响验收行为）；
- 边界判断没有加 `eps`：`|center| + r == half` 允许，浮点抖动的极端情形未处理（与 D3 的 eps 约定可统一，后续再说）。
