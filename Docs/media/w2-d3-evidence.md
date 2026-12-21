# W2-D3 验收证据（机器生成，非截图）

> 对应 06 **2.5 OBB/SAT**：12 组用例（0/15/45/90° × 相切/包含/分离）+ 1000 次检测 < 1ms。
> 本轮约定同 D2：边界/健壮性问题不单独判。

## 0. 环境与快照

| 项 | 值 |
|---|---|
| Unity | 2022.3.42f1c1，`-batchmode -nographics`，EditMode |
| 运行方式 | 隔离副本 `D:\PetParty\_acceptance_d3b`（不碰在用工程） |
| 快照时间 | 2026-12-17 17:08 |
| 源码指纹（SHA256 前 12） | `Obb2.cs 4C46521599BA` / `Obb2Tests.cs 0DBA12FCFF5A` |

## 1. 测试结果（你的套件，干净跑批）

`Docs/media/w2-d3-acceptance.xml`：

```
total="74" passed="74" failed="0" inconclusive="0" skipped="0"
start-time="2026-12-17 09:08:54Z"（= 北京时间 17:08）
```

| 组成 | 条数 | 结果 |
|---|---|---|
| 既有套件（W1 + ConfigData + RoomModel + PlacementMath） | 61 | 61/61 |
| `Obb2Tests`：3 个 `[TestCase]` 方法 × 4 角度 = 12 组；+ 性能 1 条 | 13 | 13/13 |

### 12 组用例覆盖

| 组 | 角度 | 构造（A: half(1,0.5) rot θ；B: half(0.5,0.25) rot θ+30°） | 期望 |
|---|---|---|---|
| 相切 ×4 | 0/15/45/90° | B.Center = `Axis(θ) * (1 + 0.5·cos30 + 0.25·sin30)` | false |
| 包含 ×4 | 0/15/45/90° | B.Center = A.Center | true |
| 分离 ×4 | 0/15/45/90° | B.Center = `Axis(θ) * sum * 2` | false |

> B 比 A 多转 30°，4 条轴（含 B 的两条）都被真正测到；相切约定 = 不重叠（`d >= ra+rb-eps`，eps=1e-5）。

## 2. 独立验证（探针，2026-12-17 14:21 同一 `Obb2.cs` 指纹 `4C46521599BA`）

在上一轮隔离副本里临时加了 7 条探针（不入库）：

| 探针 | 结果 |
|---|---|
| `AxisX/AxisZ` 单位长、正交、90° 时 `(0,-1)/(1,0)`（与 Unity Y 轴约定一致） | ✅ |
| `FromFurniture`：`HalfExtents = Size * scaleFactor / 2`、Center = `Pose2.Pos` | ✅ |
| 500 组随机盒子对 vs 独立参考实现（4 个角点投影的 SAT），并比对 `a.Overlaps(b) == b.Overlaps(a)` | **500/500 一致** |
| AABB 误判用例：A 方块 45°、B 在其 AABB 内但实际分离 | 返回 false ✅ |
| 贴边边界：恰贴边=false、1.99 重叠=true、2.01 分离=false | ✅ |
| **1000 次 `Overlaps` 实测** | **0.7196 ms**（< 1ms） |
| 性能用例原构造（B.Center=(1,1)）其实是分离的 | 解释上一轮 `Assert.IsTrue(r)` 失败；你已改成 B.Center=(0,0)（包含），现在通过 |

## 3. 仍未做 / 非阻塞

- `Overlaps_Contained_IsOverlap` 与 `Overlaps_Separated_IsNotOverlap` 的断言消息仍是「相切不算重叠」——复制粘贴文案，不影响判定，顺手可改。
- 教程建议的两条可选用例（不同旋转部分重叠、AABB 陷阱）没有写进你的测试文件；本轮已由探针覆盖，不扣分。
- `Obb2._eps` 是每实例字段（恒为 1e-5f），可以改成 `const`；`_overlapByOne` 返回 `false` 表示「已分开」，命名与返回值语义相反，建议改名 `IsSeparatedOn`（纯可读性）。
