# W2-D3 教程 · OBB + SAT：任意旋转的家具重叠判断

> 适用：`D:\PetParty\PetParty`（Unity 2022.3.42f1c1，内置管线）
> 对应验收：`Docs/06-acceptance.md` **2.5 OBB/SAT**（**W2 两个 Gate 之一**）
> 预计工时：**4h**（概念 30min → `Obb2` 1h → 12 组用例 1.5h → 性能 30min → 整理 30min）
> 交付口径：当前 **61** 条，新增 **13** 条（12 组用例 = 3 个方法 × 4 个 `[TestCase]`，+ 1 条性能）= **74/74** 全绿（以实际 XML 为准）

---

## 0. 一句话目标

> **给定两件家具的占地矩形（各自可旋转），在 O(1) 内判断它们是否重叠；4 个角度 × 相切/包含/分离 12 组全过，1000 次检测 < 1ms。**

**验收判据（06 原文）**：**12 组用例全过（0/15/45/90°、相切、包含、分离）；1000 次 < 1ms。**

做完这一天，你应该能不看文档手推 SAT 的公式，并解释为什么 2D 矩形只需要 4 条轴、为什么相切要单独立个约定、为什么「先算便宜的、任意一轴分离就早退」能省钱。

---

## 1. 开工前 5 分钟检查

| 检查项 | 怎么查 | 不通过会怎样 |
|---|---|---|
| D2 已通过 | 06 里 2.2/2.3/2.4 是 ☑ | 没有 D2 的 `Pose2`/`Def` 就无从算 OBB |
| 测试基线 | 跑一次全量，确认 **61/61** | 加了 13 条后分不清是谁挂的 |
| 尺寸来源 | `FurnitureDef.SizeX/SizeZ`（全尺寸）+ `PlacementMath.ScaleFactor` | 忘了乘 `scaleFactor` 或忘了 `/2`，尺寸全错 |
| 坐标系 | 房间局部 XZ：`Vector2(x, z)`，`Pose2.Pos.x/y` 分别是 X/Z | 把 `Pos.y` 当成了高度 |
| 计时方式 | `System.Diagnostics.Stopwatch`（EditMode 里能用） | 用 `DateTime.Now` 精度不够（~15ms） |
| 程序集 | 新文件放 `Assets/Scripts/Placement/` → `PetParty.Scripts` | 放 Gameplay 会让纯数学和配置绑在一起 |

跑测试的命令（同 D1）：

```powershell
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "D:\PetParty\PetParty" -runTests -testPlatform EditMode `
  -testResults "D:\PetParty\PetParty\Docs\media\editmode-results.xml" `
  -logFile "D:\PetParty\PetParty\Docs\media\unity-test.log"
```

> ⚠️ 别加 `-quit`；跑前退出编辑器（或像验收时那样拷到隔离副本跑）；批处理退出可能卡在 UnityConnect，结果写完就可以 `Stop-Process`。

---

## 2. 先懂这 6 个概念（D3 的全部理论）

### 2.1 为什么不能用 AABB 代替

家具转 45° 之后，它的轴对齐包围盒（AABB）会**膨胀**：半宽从 `hx` 变成 `hx·|cosθ| + hz·|sinθ|`（θ=45° 时是 `(hx+hz)/√2`，面积能多出好几倍）。

```
    AABB          OBB（真实占地）
 ┌─────────┐         ◇
 │  ◇◇◇◇  │      ◇◇◇◇    ← 两个盒子实际上没碰，
 │ ◇◇◇◇◇◇ │     ◇◇◇◇◇◇      但 AABB 说"重叠"
 └─────────┘
```

后果**不是**「判定偏宽松」那么轻：两个斜放的家具在角落明明有空隙，AABB 却判重叠 → 玩家放不进去；反向的错误也有（AABB 是**保守**的，误报只会多不会少，但堵死就等于玩法坏了）。

**为什么不能「放的时候算一次 AABB 存起来」？** 旋转一变就得重算，边界也随位置变 —— 那是派生数据，R5 的老毛病。每次查询从 OBB 现算（4 条轴、几十次乘加），比存两张 AABB 便宜。

### 2.2 OBB 只需要三个量 + 两条轴

| 数据 | 是什么 | 来源 |
|---|---|---|
| `Center` | 家具中心在房间局部 XZ 的坐标 | `Pose2.Pos` |
| `HalfExtents` | **半**宽 / **半**深（不是全尺寸！） | `Def.SizeX * scale / 2`、`Def.SizeZ * scale / 2` |
| `RotY` | 朝向（度） | `Pose2.RotY` |
| `AxisX` / `AxisZ` | 两条正交单位轴，在房间 XZ 平面内 | 由 `RotY` 算出并**缓存** |

**不要存 4 个角点**：角点是派生的，存了就要在每次改姿态时重算，还要担心它和 Center/Rot 不一致。
**不要每帧算 sin/cos**：`Overlaps` 会被 D4 空间索引在成千上万次候选检查里调用；构造 `Obb2` 时算一次 `AxisX/AxisZ` 就够。

**Unity 的 Y 轴方向**：绕 Y 旋转 θ 度时，局部 +X 方向在 (x, z) 里是 `(cosθ, -sinθ)`，局部 +Z 是 `(sinθ, cosθ)`（因为 Unity 是左手系，`Quaternion.Euler(0,90,0) * Vector3.forward == Vector3.right`）。
> SAT 的结论只和**轴的直线方向**有关，正负不影响结果；但两条轴必须互相垂直且是单位长。写进注释，以后做交互点/朝向时别再改乱。

![AxisX / AxisZ 参数与结果](media/w2-d3-axes.png)

> 图：`AxisX / AxisZ` 的输入（`RotY`，度）和输出（两个单位向量），以及它们如何一路传给 `ProjectRadius`（图 1）与 `Overlaps`（图 2）。
> 三张图串起来：`Pose2.RotY → AxisX/AxisZ（构造 Obb2） → ProjectRadius(u) 得 ra/rb（图 1） → Overlaps 比 d 与 ra+rb（图 2） → bool`。

### 2.3 SAT 定理：两个凸体不相交 ⇔ 存在一条「分离轴」

把两个盒子分别投影到某条轴上，得到两段区间。如果某条轴上两段区间**不重叠**，两个盒子就一定不相交 —— 这条轴叫分离轴。

**关键结论**：对 2D 多边形，候选分离轴只需要取「两个多边形的**边法线**」。矩形只有两组平行边，所以：

```
候选轴 = A 的 AxisX、A 的 AxisZ、B 的 AxisX、B 的 AxisZ   —— 一共 4 条，不是 8 条也不是所有方向
```

> 为什么是边法线就够：如果不相交，一定可以画一条分离直线；把这条直线平行移动到刚好贴着某个多边形的某条边，仍然分离 —— 那条边的法线就是一条分离轴。矩形边的法线正是它的两条局部轴。

**4 条轴都试完还没分开 → 重叠。** 不要「试到第一条就说重叠」，反过来才对：**任意一条分离 → 立即不重叠**。

### 2.4 投影半径公式

固定一条轴 `axis`，盒子「在轴上占多宽」的一半 = 投影半径：

```
r = hx · |dot(axis, AxisX)| + hz · |dot(axis, AxisZ)|
```

- `hx`、`hz` 是**半**长，方向 `AxisX`、`AxisZ` 是盒子的两条局部轴；
- 绝对值来自「四个角的投影可能落在中心两侧」—— 顶点投影取最大，等价于两轴贡献之和；
- 两个盒子的中心差在轴上的投影是 `d = |dot(cB - cA, axis)|`；
- **分离条件**：`d > rA + rB`（相切的处理见 2.5）。

> 面试口径：这一步是「把 OBB 在任意轴上的投影宽度化成两个点积」，没有三角函数、没有开方，一条轴 6 次乘法。

![ProjectRadius 参数与结果](media/w2-d3-projection.png)

> 图：`ProjectRadius(axis)` 的输入（候选轴 `u`、盒子的 `AxisX/AxisZ/HalfExtents`）与返回值 `r`。注意 **`Center` 不参与**——它只回答「在 `u` 上有多宽」。

![ProjectRadius 为什么是两项相加](media/w2-d3-projection-decompose.png)

> 图：把支撑角（盒子沿 `u` 最远的那个角）拆成 `C + hx·AxisX + hz·AxisZ`。两条半边向量各自投影到 `u`：
> `hx·|u·AxisX| = 0.259`（红段）与 `hz·|u·AxisZ| = 0.483`（绿段），首尾相接 → `r = 0.742`。
> 代数上：`dot(P−C, u) = s·hx·(AxisX·u) + t·hz·(AxisZ·u)`；取 `s, t` 使两项都为正，即得 `hx|AxisX·u| + hz|AxisZ·u|`。

### 2.5 「相切」到底算不算重叠：**必须自己定死一个约定**

数学上 `d == rA + rB` 正好是「贴边」。两种实现只差一个比较符：

| 约定 | 判定式（分离） | 语义 | 对本项目的影响 |
|---|---|---|---|
| **相切 = 不重叠**（推荐） | `d >= rA + rB - eps` | 贴边可以放 | 两件家具沿格线贴边时是合法摆放；网格吸附后相切很常见 |
| 相切 = 重叠 | `d > rA + rB` | 必须留空隙 | 网格摆放会莫名其妙「差一点点放不进去」 |

推荐 **相切 = 不重叠**。由于浮点误差，`d` 和 `rA+rB` 在旋转角度下可能差 `1e-6`，所以加一个小容差：

```
eps = 1e-5f   // 1e-5 米 = 0.01 毫米，肉眼不可见
```

**代价要写进 report**：`1e-5` 内的微小重叠会被放过。这个量级对装修摆放没有意义，但你要知道自己在允许什么。

12 组用例里的「相切」按你定的这个约定断言 —— **代码、测试、report 三处必须是同一个约定**。

### 2.6 为什么「任一轴分离就早退」

大多数玩家操作下，两件家具是**离得远**的：试到 `A.AxisX` 或 `A.AxisZ` 时就分出结果，不再算 B 的两条轴。4 条轴全试是 `O(1)`，早退让它平均更快；而且不写早退，`Overlaps` 要跑完 4 次才能返回 false。

代价几乎为零（一条 `if`），所以顺序写成「先 A 后 B」（A 的轴命中率更高：A 是「正在被拖的那件」，和周围家具相比通常先沿自己的边分开）。

---

## 3. 目录与文件清单

```
Assets/Scripts/Placement/
    Obb2.cs              ← 新增：OBB 值类型 + Overlaps（纯数学，不依赖生成物）

Assets/Tests/EditMode/
    Obb2Tests.cs         ← 新增：12 组用例 + 1 条性能用例
```

**只加两个文件**。理由：

| 不放哪 | 为什么 |
|---|---|
| 不改 `RoomModel` | 重叠是纯几何查询，不是数据层状态；W2-D4 的检查链才把它接进 `RoomModel` 之外 |
| 不放 `GamePlay/` | `Obb2` 不读配置（尺寸由调用方传进来），属于 `PetParty.Scripts`；EditMode 测试直接能测 |
| 不建 `PlacementValidator` | 那是 D4 / 2.7 的事；今天只回答「两个盒子碰没碰」这一个问题 |

> `Obb2` 只被 `FromFurniture` 用到 `FurnitureDef`/`Pose2`，都在 `Scripts` 里，不会碰 `Config.Generated`。这就是 D1 §3 那条依赖方向的红利。

---

## 4. 文件 1：`Obb2` 签名（照抄）

```csharp
namespace PetParty.Placement
{
    /// <summary>房间 XZ 平面内的旋转矩形（OBB）：中心 + 半长宽 + 朝向。只做几何，不碰数据层。</summary>
    public readonly struct Obb2
    {
        public readonly Vector2 Center;
        public readonly Vector2 HalfExtents;   // x=半宽(X 方向)，y=半深(Z 方向)
        public readonly float RotY;            // 度
        public readonly Vector2 AxisX;         // 局部 X 轴在 XZ 平面的方向（单位向量）
        public readonly Vector2 AxisZ;         // 局部 Z 轴

        public Obb2(Vector2 center, Vector2 halfExtents, float rotY);

        /// <summary>由 Def + Pose + 缩放倍率构造；half = Size * scaleFactor / 2。</summary>
        public static Obb2 FromFurniture(FurnitureDef def, Pose2 pose, float scaleFactor);

        /// <summary>该盒在任意轴上的投影半径。</summary>
        public float ProjectRadius(Vector2 axis);

        /// <summary>是否重叠（相切约定见 §2.5）。</summary>
        public bool Overlaps(in Obb2 other);
    }
}
```

### 4.1 三个实现要点

1. **构造函数里算 `AxisX/AxisZ` 并缓存**，不要在 `Overlaps` 里算 `Mathf.Cos/Sin`。`Overlaps` 可能被调用成千上万次。
2. **`FromFurniture` 做单位换算**：`SizeX/SizeZ` 是**全尺寸**，`HalfExtents = new Vector2(def.SizeX, def.SizeZ) * (scaleFactor * 0.5f)`；`scaleFactor` 用 `PlacementMath.ScaleFactor(pose.ScaleIndex, def.ScaleMin, def.ScaleMax)` 得到。
3. **不要用数组/LINQ 存 4 条轴**：`new Vector2[]{...}` 每次调用都分配，D4 的千件场景会变成 GC 来源（R3）。直接写 4 个 `if` 或一个 `private static bool SeparatedOn(...)` 小函数。

### 4.2 `Overlaps` 的结构（不是完整代码，先自己想）

```
Overlaps(other):
    if SeparatedOn(this.AxisX,   this, other) return false   // ← 每一条都可能早退
    if SeparatedOn(this.AxisZ,   this, other) return false
    if SeparatedOn(other.AxisX,  this, other) return false
    if SeparatedOn(other.AxisZ,  this, other) return false
    return true                                           // 4 条都没分开 → 重叠

SeparatedOn(axis, a, b):
    d  = Abs(dot(b.Center - a.Center, axis))
    ra = a.ProjectRadius(axis)
    rb = b.ProjectRadius(axis)
    return d >= ra + rb - eps      // ← 这个比较符就是 §2.5 的约定
```

**四条轴一条都不能漏**：少 `other.AxisX/AxisZ` 时，两个**不同旋转**的盒子会出现「A 的轴上都重叠、其实被 B 的边分开」的假阳性；而且只在某些角度复现。测试里的 B 一定要和 A 不同角度（见 §6.2）。

![Overlaps 参数与结果](media/w2-d3-overlaps.png)

> 图：`Overlaps` 的输入（`this` / `other` 两个 `OBB2`）与结果（`bool`）。每条候选轴上比较两段投影区间：`d >= ra+rb-eps` 即这条轴分开，立即 `return false`；4 条都分不开才 `return true`。

---

## 5. 测试：12 组用例怎么写才不是自我安慰

### 5.1 测试夹具（建议）

```csharp
const float Eps = 1e-5f;

static Obb2 Box(Vector2 center, float hx, float hz, float angle)
    => new Obb2(center, new Vector2(hx, hz), angle);

// A 的局部 X 轴在世界（房间）XZ 里的方向；用来把 B 放到「沿 A 的边」的位置
static Vector2 AX(float angle)
{
    float r = angle * Mathf.Deg2Rad;
    return new Vector2(Mathf.Cos(r), -Mathf.Sin(r));
}
```

### 5.2 12 组的构造（照这个设计，别全用相同旋转）

**为了让 4 条轴都被测到，B 的角度固定比 A 多 30°。**

| 参数 | A | B |
|---|---|---|
| `HalfExtents` | `(1.0, 0.5)` | `(0.5, 0.25)` |
| `RotY` | `θ` | `θ + 30°` |
| `Center` | `(0, 0)` | 见下 |

`A` 沿自己 X 轴的半径是 `1.0`；`B` 沿 A 的 X 轴的半径是 `0.5·cos30° + 0.25·sin30° = 0.5580`。令 `sum = 1.5580`。

| 组 | B 的 Center | 期望 `Overlaps` | 说明 |
|---|---|---|---|
| **相切** | `CenterA + AX(θ) * sum` | **false**（按「相切=不重叠」） | 沿 A 的 X 轴贴边；四条轴都只「刚好不分开」 |
| **包含** | `CenterA` | **true** | B 完全被 A 包住（B 沿 A 两轴的半径 0.558 / 0.467 都小于 A 的 1.0 / 0.5） |
| **分离** | `CenterA + AX(θ) * sum * 2` | **false** | 拉到两倍距离，A 的 X 轴第一条就分开 |

角度 `θ ∈ {0°, 15°, 45°, 90°}` → `3 × 4 = 12` 组。

推荐写成 3 个 **[TestCase]** 方法（这样是 12 个用例行，和「12 组」一一对应）：

```
[TestCase(0f)] [TestCase(15f)] [TestCase(45f)] [TestCase(90f)]
public void Overlaps_Touching_IsNotOverlap(float angle)

[TestCase(0f)] [TestCase(15f)] [TestCase(45f)] [TestCase(90f)]
public void Overlaps_Contained_IsOverlap(float angle)

[TestCase(0f)] [TestCase(15f)] [TestCase(45f)] [TestCase(90f)]
public void Overlaps_Separated_IsNotOverlap(float angle)
```

> 注意：角度必须**用浮点**传，`[TestCase(0f)]` 这种写法 Unity 1.1.33 的 Test Framework 支持。若你更习惯 12 个独立 `[Test]` 也可以，名字里带角度就行（验收看用例数与通过率）。

### 5.3 额外两条（强烈建议，不计入 12 组）

| 用例 | 构造 | 断什么 |
|---|---|---|
| `Overlaps_DifferentRotation_UsesBothBoxesAxes` | A: center (0,0) half (1,1) rot 0°；B: center (0.8,0.2) half (0.3,0.3) rot 45°（两轴方向都不同） | 必须 **true**；只测 A 的两条轴的错误实现会在这里挂 |
| `Overlaps_RotatedBox_NotFooledByAabb` | A: center (0,0) half (1,1) rot 45°（AABB 半宽 ≈1.414）；B: center (1.3,1.3) half (0.2,0.2) rot 0° | **false**；AABB 会判重叠（B 在 A 的 AABB 内），OBB 要判不重叠 |

第二条直接对应 2.1 的图画：这是最经典的「用 AABB 就会错」的用例，面试也能拿出来讲。

### 5.4 性能用例

```csharp
[Test]
public void Overlaps_1000Checks_Under1Ms()
{
    var a = Box(new Vector2(0f, 0f), 1f, 0.5f, 0f);
    var b = Box(new Vector2(1.0f, 0f), 0.5f, 0.25f, 30f);

    bool r = false;
    for (int i = 0; i < 100; i++) r = a.Overlaps(b);   // JIT 预热，不计入

    var sw = System.Diagnostics.Stopwatch.StartNew();
    for (int i = 0; i < 1000; i++) r = a.Overlaps(b);
    sw.Stop();

    Assert.Less(sw.Elapsed.TotalMilliseconds, 1.0,
        $"1000 次 OBB 检测耗时 {sw.Elapsed.TotalMilliseconds:F3} ms，要求 < 1ms");
    Assert.IsTrue(r, "这组应重叠（防止编译器把循环优化掉）");   // 按你的构造改期望
}
```

**三个细节**：

1. **只计时 `Overlaps` 调用**（`Box` 构造在循环外），否则测到的是 `cos/sin` 的开销；
2. **预热 100 次**，别把 JIT 算进 1000 次；`r` 最后断言一次，防止整个循环被优化掉；
3. 测的是**同一对盒子**，所以这是「纯检测成本」；D4 里会换成不同候选对，但结论一致。

> 4h 的 D3 里，性能用例的花费最小（10 分钟），价值最高：它保证你没在 `Overlaps` 里偷偷 `new` 或者算三角函数。跑出来通常是 0.05–0.15 ms，远低于 1ms。

---

## 6. 跑测试与判读

1. 跑到 **`total="74" passed="74" failed="0"`**（61 + 12 + 1；加了 §5.3 的两条则 76）。
2. 看性能用例的断言消息里打印的毫秒数，填进 `w2-report.md` 的「数据」段（带环境：EditMode / 本机）。

| 现象 | 原因 | 处理 |
|---|---|---|
| 相切组挂（返回 true） | 比较符写成了 `>` 而不是 `>=`，或没加 eps | 对照 §2.5 定死约定；**同一处同时改实现和测试** |
| 包含组挂 | `HalfExtents` 传了全尺寸而不是一半 | `Size * scaleFactor * 0.5` |
| 只有 15° / 45° 挂 | 轴公式算错（用了全尺寸？角度弧度？轴没垂直？） | 用 `(cosθ, -sinθ)` / `(sinθ, cosθ)`，检查 `AxisX·AxisZ == 0` |
| 不同旋转那组挂 | 只检查了 A 的两条轴，漏了 `other.AxisX/AxisZ` | 4 条都加回来 |
| 性能 > 1ms 很多 | 每次 `Overlaps` 里算 trig / `new` / LINQ | 轴在构造时缓存；`Overlaps` 只做乘加 |
| 性能略超 1ms（0.9–1.2） | 没预热 / 环境被其他进程占着 | 先预热、确认无其他 Unity 在跑；仍超就是实现里有分配 |
| 测试数不是 74 | `[TestCase]` 没被计入 / 文件没放进 Tests 目录 | 看 Test Runner 的列表；确认测试程序集含 `PetParty.Scripts`（已含） |

---

## 7. 验收对照与证据

### 7.1 2.5 怎么满足

| 06 项 | 通过标准 | 这一天怎么满足 |
|---|---|---|
| **2.5 OBB/SAT** | 12 组用例全过（0/15/45/90°、相切、包含、分离）；1000 次 < 1ms | §5.2 的 12 组 + §5.4 的性能用例；另加 §5.3 两条防漏测 |

### 7.2 证据（`Docs/media/`，不要求手拍截图）

| 文件 | 内容 |
|---|---|
| `w2-d3-acceptance.xml` | 全量 EditMode 结果（含 12 组 + 性能用例，74/74） |
| `w2-d3-evidence.md` | 机器证据汇总：环境、源码指纹、用例清单、1000 次耗时、源码中无 `new`/`LINQ`/每帧 trig |

`w2-sat-tests.png` 留作可选（想给面试官看的话）。

---

## 8. 常见坑（按「症状 → 原因」）

| 症状 | 原因 | 处理 |
|---|---|---|
| 所有用例都通过但 D4 一接就错 | 12 组全是同角度（只测了 A 的轴） | B 转 30°；加 §5.3 两条 |
| 旋转后判定比 AABB 还宽 | 把全尺寸当半长，或漏乘 `scaleFactor` | `* 0.5f`，`ScaleFactor` |
| 45° 的墙角判错 | 轴公式用了 `(cos, sin)` 但 Z 轴没跟它垂直 | 两条轴要么 `(cos,-sin)/(sin,cos)` 成对，要么直接从 `Quaternion.Euler` 取 forward/right 再投到 XZ |
| 相切时有时 true 有时 false | 浮点 `d - (ra+rb)` 在 ±1e-6 抖动 | 用 §2.5 的 eps 约定 |
| 性能用例偶发超 1ms | 每次循环里 `new Obb2`、`Mathf.Cos/Sin`、LINQ | 构造在计时外；轴缓存；零分配 |
| 1000 次 0.01ms 但 D4 很慢 | D4 测的是「候选数 × 检查」，不是 D3 的单次成本 | D4 再优化空间索引，别在这里塞 |
| `[TestCase]` 没显示 12 条 | Test Runner 折叠了方法 | 展开看；或改成 12 个 `[Test]` |

---

## 9. 自查清单（交之前逐条打勾）

- [ ] `Obb2` 是 `readonly struct`，字段 `Center/HalfExtents/RotY/AxisX/AxisZ`
- [ ] `AxisX/AxisZ` 在构造时缓存，`Overlaps` 里没有 `Mathf.Cos/Sin`
- [ ] `HalfExtents` 是**半**长宽，`FromFurniture` 里乘了 `scaleFactor`
- [ ] 4 条轴都检查了，且任意一条分离立即 `return false`
- [ ] 相切约定已定死（`>=` + eps），代码/测试/report 一致
- [ ] 12 组用例覆盖 0/15/45/90° × 相切/包含/分离，且 **B 与 A 不同旋转**
- [ ] 额外两条：不同旋转部分重叠 = true；AABB 误判用例 = false
- [ ] 性能用例：1000 次 < 1ms，打印实际 ms
- [ ] `Overlaps` 无 `new` / 无 LINQ / 无数组分配
- [ ] 全量 **74/74**（或 76/76）；`w2-d3-acceptance.xml` 与 `w2-d3-evidence.md` 放 `Docs/media/`
- [ ] `w2-report.md` 追加 D3 小节（「3 个关键决定」里写上「相切约定」这条）

---

## 10. 卡住了怎么分诊

| 症状 | 先看 | 大概率原因 |
|---|---|---|
| 编译不过，`FurnitureDef` 找不到 | §3 | `Obb2.cs` 不在 `Scripts/Placement/`；或 `using PetParty.Placement;` 没写 |
| 所有用例都 false | §2.4 | 分离判断的比较符反了，或 `ProjectRadius` 返回 0（`HalfExtents` 没传） |
| 所有用例都 true | §4.2 | 只写了 `return true` 没走 4 条轴；或循环里 `return false` 写错位置 |
| 15°/45° 挂，0/90° 过 | §2.2 | 轴公式错（角度单位、Z 轴不垂直） |
| 性能用 `Stopwatch` 测出来是 0 | 计时 | 编译器把循环优化掉了：把结果做 `Assert`，或累加后判断 |
| 需要更多用例 | §5.3 | 加「两件都旋转不同角度」的组合，优先覆盖 B 的两条轴 |

---

## 附录 A：参考实现（**先自己写，卡住 30 分钟再看**）

<details>
<summary>展开看核心实现</summary>

```csharp
using UnityEngine;

namespace PetParty.Placement
{
    public readonly struct Obb2
    {
        public readonly Vector2 Center;
        public readonly Vector2 HalfExtents;
        public readonly float RotY;
        public readonly Vector2 AxisX;
        public readonly Vector2 AxisZ;

        const float Eps = 1e-5f;   // 相切容差（1e-5m）

        public Obb2(Vector2 center, Vector2 halfExtents, float rotY)
        {
            Center = center;
            HalfExtents = halfExtents;
            RotY = rotY;

            float rad = rotY * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            AxisX = new Vector2(c, -s);
            AxisZ = new Vector2(s, c);
        }

        public static Obb2 FromFurniture(FurnitureDef def, Pose2 pose, float scaleFactor)
        {
            Vector2 half = new Vector2(def.SizeX, def.SizeZ) * (scaleFactor * 0.5f);
            return new Obb2(pose.Pos, half, pose.RotY);
        }

        public float ProjectRadius(Vector2 axis)
        {
            return Mathf.Abs(Vector2.Dot(axis, AxisX)) * HalfExtents.x
                 + Mathf.Abs(Vector2.Dot(axis, AxisZ)) * HalfExtents.y;
        }

        public bool Overlaps(in Obb2 other)
        {
            if (SeparatedOn(AxisX, this, other)) return false;
            if (SeparatedOn(AxisZ, this, other)) return false;
            if (SeparatedOn(other.AxisX, this, other)) return false;
            if (SeparatedOn(other.AxisZ, this, other)) return false;
            return true;
        }

        static bool SeparatedOn(Vector2 axis, in Obb2 a, in Obb2 b)
        {
            float d = Mathf.Abs(Vector2.Dot(b.Center - a.Center, axis));
            float ra = a.ProjectRadius(axis);
            float rb = b.ProjectRadius(axis);
            return d >= ra + rb - Eps;   // 相切 = 不重叠（§2.5 的约定）
        }
    }
}
```

</details>

---

## 附录 B：这一天的 4 个面试问题

1. **为什么不能用 AABB？** → 旋转后包围盒膨胀（45° 时面积多好几倍），会把有空隙的摆放判成重叠；OBB 用半长+朝向精确表示。
2. **SAT 为什么只需 4 条轴？** → 2D 凸多边形若有分离直线，可以平移到贴着某条边；边的法线就是矩形的两条局部轴；两个矩形共 4 条唯一轴。
3. **`r = hx·|dot(axisX, axis)| + hz·|dot(axisZ, axis)|` 怎么来的？** → 投影半径 = 两个局部轴在目标轴上投影的绝对值 × 各自半长之和（顶点投影的极值）；`|dot(cB-cA, axis)| > ra+rb` 即分离。
4. **为什么相切要单独约定、还要 eps？** → `d == ra+rb` 在浮点下不可能可靠命中；先决定业务语义（推荐相切不算重叠），再用 `1e-5` 容差保证边界稳定，且用例要按该约定断言。

---

*本文件是 W2-D3 的施工图。卡住先看 §10 分诊表，再翻附录 A。*
