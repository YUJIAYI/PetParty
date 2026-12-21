# W2-D2 教程 · 拾取 + 幽灵：坐标、射线求交、网格吸附、MPB 染色

> 适用：`D:\PetParty\PetParty`（Unity 2022.3.42f1c1，内置管线，Legacy Input）
> 对应验收：`Docs/06-acceptance.md` **2.2 位姿 / 2.3 幽灵预览 / 2.4 拾取**
> 预计工时：**3h**（概念 25min → 五个文件 1.5h → 场景搭建 20min → 调+录屏 45min）
> 交付口径：**三张录屏/截图**（`w2-d2-*.mp4`）+ 5 条 `PlacementMathTests`

---

## 0. 一句话目标

> **鼠标指到房间地面上的哪一格，幽灵就在那一格的格心、以 15° 为步进、按档位缩放，半透明地站着；它合法就绿、非法就红；松手才写数据。**

做完这一天，你应该能在任意相机角度下把一件家具「放」到房间的任意格子上，而且**场景里没有一件手摆家具**——所有显示对象都是代码按数据生成的。

### 三条验收判据（06 原文）

| 项 | 原文 | 这一天的核心考点 |
|---|---|---|
| 2.2 位姿 | 只绕 Y；缩放走档位；房间根移动/旋转后家具跟随 | **局部坐标**是唯一的真相，世界坐标是算出来的 |
| 2.3 幽灵 | 无 Collider、单独 Layer；`MaterialPropertyBlock`、无 `new Material`；红绿即时 | 幽灵是**渲染对象**，不是物理对象 |
| 2.4 拾取 | 屏幕射线 + 地面平面求交；任意角度落点正确；吸附无抖 | **射线 × 平面**，不是 `Physics.Raycast` |

---

## 1. 开工前 5 分钟检查

| 检查项 | 怎么查 | 不通过会怎样 |
|---|---|---|
| **D1 的适配器能用** | `GamePlay/ConfigFurnitureDefSource.cs` 里 `TryGet` 能返回真 `FurnitureDef`（不是 `NotImplementedException`） | D2 第一行就卡住：**拿不到 `SizeX/SizeZ` 就没法算幽灵大小**，拿不到 `Placement` 就没法分墙/地 |
| `RoomModel` 的校验是全的 | `Add` 和 `SetPose` 都挡非法位姿 | 你今天要引入「射线求交」，它正好会产出 `NaN/Inf`，缺口会立刻被你踩到 |
| 测试基线 | 至少 **55/55** 绿；今天加完是 60 | 基线不干净，加了测试分不清谁挂的 |
| Scene | `Assets/Scenes/SampleScene.unity` 能打开，里面有 `Main Camera` | 没相机就没 `ScreenPointToRay` |
| 输入方式 | `Project Settings → Player → Active Input Handling` = **Input Manager (Old)** | 现在是 Legacy Input；W5 才切 Input System，今天别提前切 |

> D1 没验收完也可以先做 D2 的**纯数学部分**（`PlacementMath` + 测试），那部分不依赖配置。但 `GhostView` 的尺寸必须等适配器。

---

## 2. 先懂这 7 个概念（D2 的全部理论）

### 2.1 为什么只存「局部坐标」

房间根（`RoomRoot`）是一个普通 `Transform`，它可以被移动、被旋转（W7 甚至会被变形）。家具的真相必须是**相对房间的局部坐标**：

```
世界坐标 = RoomRoot.TransformPoint(局部坐标)      // 视图用
局部坐标 = RoomRoot.InverseTransformPoint(世界坐标) // 拾取用
```

反例：存世界坐标。房间根一转，所有家具的存档数据就全错了 —— 因为它们记的是「那个时刻的世界位置」。**这和 D1 的「Record 不存 Transform」是同一条原则的两面：只存「能重建世界的最小集」，重建时再乘上房间的变换。**

**为什么只绕 Y？** 家具贴地，倾斜没有意义；而绕 X/Z 旋转会让 OBB 计算从 2D 变 3D，D3 的 SAT 直接翻倍。用 `float RotY`（度）而不是 `Quaternion`，是为了存档小、比较简单、可读。

### 2.2 为什么缩放存「档位」不存「倍率」

连续缩放（每帧一个不同的 `localScale`）会带来三个连锁成本：

1. **存档体积**：3 个 float（12B）× 1000 件 = 12KB，而档位是 1 个 int（4B）；
2. **碰撞每帧变**：OBB 的半长宽随 scale 变 → 空间索引要重建、候选集要重算；
3. **同步飘移**：两端各自插值缩放，浮点误差累积 → 视觉不一致。

档位是**离散的**：`0/1/2` 三档，对应 `ScaleMin / 中间 / ScaleMax`。倍率是**派生数据**（能从 `Def.ScaleMin/ScaleMax + ScaleIndex` 算出来），所以不存 —— 这正是红牌 **R5** 的正面做法。

> 追问准备：档数写死 3 行不行？→ 行，但档数要作为常量集中在一处（`PlacementMath.ScaleCount`），以后变 5 档只改一个地方。

### 2.3 为什么「射线 × 平面」而不是 `Physics.Raycast`

| 方案 | 需要什么 | 问题 |
|---|---|---|
| `Physics.Raycast` | 地面有 Collider，且家具也要有 Collider 才能「拾取家具」 | **红牌 R1**：家具可能没有 Collider；而且会被幽灵、UI、装饰物挡住；命中排序不可控 |
| **射线 × 数学平面** | 只需要知道「地面在哪个高度」 | 没有物理依赖，任何角度都精确，代价是一次除法和几次点乘 |

地面高度从哪来？不是 `Raycast` 找的，而是**房间根上的一个配置值**（`GroundY`，默认 0，地板抬高就改它）。几何信息用数据描述，而不是靠场景里碰巧有一个碰撞体。

**退化情况（必须处理）**：射线与地面**平行**时分母为 0 → `t = ±∞` 或 `NaN`。这正是 D1 里 `Pose2` 的「位姿有限性校验」要挡的东西的来源，闭环了。

### 2.4 网格吸附为什么是 `floor` + 半格

```
p' = floor(p / cell) * cell + cell / 2
```

- `floor` 而不是 `Round`：`floor` 的边界固定在格线上（`p = k·cell`），`Round` 的边界在 `(k+0.5)·cell`，配合 `+cell/2` 会让「格线」和「舍入边界」错位半格，视觉上像在格线上跳。
- `+ cell/2`：把坐标搬到**格心**。为什么对齐格心而不是格角？因为家具的旋转中心在几何中心，对齐格心后「转 90° 还在同一格」；对齐格角的话，转 90° 会甩出半格。

**关于抖动**：吸附本身每格会有一次跳变，这是预期的（网格吸附就该跳格）。真正让人眼晕的是**跟随延迟**——如果你对幽灵位置做 `Lerp`/`SmoothDamp`，快速移动时幽灵落后、停下时追赶，看起来就是「飘」。**幽灵位置每帧直接赋值，不要插值。**

**关于大件家具**：`1.0 × 0.6` 的衣柜按中心对齐会压到相邻格线上。这是**设计决定**，不是 bug：D3 的 SAT 才管「压到别的家具没有」。写进 report 的一句话：「对齐策略 = 中心对格心；大件跨格问题留给 2.5 的 OBB 判重叠」。

### 2.5 幽灵为什么必须「单独 Layer + 无 Collider」

| 要求 | 为什么 |
|---|---|
| **无 Collider** | 幽灵是预览，不参与拾取/物理。有 Collider 的话，D5 选中家具时射线会先打到幽灵自己；D3 的 SAT 也可能把幽灵当成真家具 |
| **单独 Layer（`Ghost`）** | ① 相机 culling mask 可以一键关掉（截图、小地图、D4 分块）；② 以后要「只画幽灵不画别的」时不用遍历层级；③ 射线可以 `~(1<<Ghost)` 屏蔽 |
| **半透明** | 让玩家看见它底下的地板和已有家具，判断叠没叠 |

> 常见坑：`GameObject.CreatePrimitive(PrimitiveType.Cube)` **默认带 BoxCollider**。用它搭幽灵必须立刻 `Destroy(go.GetComponent<Collider>())`，否则你会在 D5 花两小时排查「为什么点不中家具」。

### 2.6 `MaterialPropertyBlock` 是什么，为什么不能 `new Material`

Unity 里「改这个物体的颜色」有两条路：

| 做法 | 发生了什么 | 代价 |
|---|---|---|
| `renderer.material.color = c` | 会**复制**一份材质实例（`Instantiate`） | 每个物体一份材质 → **打断合批**，每次改还产生 GC。红牌 R3 |
| `renderer.sharedMaterial.color = c` | 改的是共享材质 | **所有用这个材质的物体一起变色** |
| **`MaterialPropertyBlock`** | 只往这个 renderer 塞一份「属性覆盖表」，材质还是共享的那一份 | 零材质拷贝、零 GC（复用同一个 MPB 实例）、仍可合批 |

```csharp
static readonly int ColorId = Shader.PropertyToID("_Color");  // 只算一次，别每帧拼字符串（R3）

readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();  // 复用，不要每次 new

void SetColor(Color c)
{
    _mpb.SetColor(ColorId, c);
    _renderer.SetPropertyBlock(_mpb);   // 只改 _mpb 不 Set 回去 = 不生效
}
```

**内置管线用 `_Color`，URP 用 `_BaseColor`** —— W6 接 URP 时这里会踩，同时 MPB 还会和 SRP Batcher 冲突（这是四张技术卡里要写的一条）。今天先记住：**属性名不要硬编码在业务代码里，存成 `static readonly int`。**

### 2.7 「移动幽灵」和「写数据」必须分开

| 时机 | 做什么 | 频率 |
|---|---|---|
| 每帧 | 读输入 → 算位姿 → **移动幽灵** + 染色 | 60 次/秒 |
| 松手那一刻 | `RoomModel.Add(...)` → 生成正式视图 | 1 次/次放置 |

如果每帧都写 `RoomModel`：版本号每秒涨 60、`Changed` 事件每秒发 60 次、W3 的撤销栈会被塞满「微调」步、W7 的同步会把每一帧的移动都同步出去。**这就是 2.8「提交才写数据」的前半条，今天先把它做对。**

---

## 3. 目录与文件清单

```
Assets/Scripts/Placement/          ← 纯逻辑/数学，不引用生成物（D1 已建）
    PlacementMath.cs               ← 新增：吸附、角度量化、档位→倍率（静态纯函数）
    RoomFrame.cs                   ← 新增：房间根 ↔ 局部坐标的换算 + 临时范围判断

Assets/GamePlay/                   ← 适配层（D1 已建 asmdef）
    RoomBootstrap.cs               ← 新增：临时组合根（Game.Init → 预加载 → defs → RoomModel → 建场景）
    GroundPicker.cs                ← 新增：屏幕点 → 射线 → 与地面平面求交 → 局部坐标
    GhostView.cs                   ← 新增：幽灵对象（Layer/无 Collider/MPB 染色/尺寸）
    PlacementPreviewer.cs          ← 新增：每帧驱动（输入 → 位姿 → 幽灵 → 松手提交）

Assets/Tests/EditMode/
    PlacementMathTests.cs          ← 新增：5 条

Assets/Scenes/SampleScene.unity    ← 改：加 [Room] 与 Floor，挂 RoomBootstrap
ProjectSettings/TagManager.asset   ← 改：加 Layer 8 = Ghost
```

**程序集边界怎么判断**（沿用 D1 的口诀：新文件放哪 = 它属于哪个程序集）：

| 文件 | 为什么放这 |
|---|---|
| `PlacementMath` | 纯数学，将来 D3/D4 还要用；要能被 EditMode 测 → `PetParty.Scripts` |
| `RoomFrame` | 只依赖 `Transform` + `Pose2`，不需要配置 → `PetParty.Scripts` |
| `GroundPicker` / `GhostView` / `PlacementPreviewer` | 是「表现层」，用到 `FurnitureDef`（脚本侧）和场景对象 → `PetParty.Gameplay`（这一层以后还会放 prefab 加载适配器） |
| `RoomBootstrap` | 同时看到 `ConfigData`（生成物）+ `ConfigFurnitureDefSource`（适配器）→ 只能放 `GamePlay` |

---

## 4. 场景准备（20 分钟，一次做完）

1. **加 Layer**：`Project Settings → Tags and Layers`，把 **`Layer 8`** 命名为 `Ghost`。
   > 0–7 是 Unity 内置槽位（3/6/7 是保留空位），从 8 开始才是你的。
2. **房间根**：`SampleScene` 里新建空物体 `[Room]`，位置 `(0,0,0)`、旋转 `(0,0,0)`、缩放 `(1,1,1)`。
   - 子物体 `Floor`：`3D Object → Plane`，`Scale (5,1,5)`，`Position (0,0,0)`（Plane 顶面在 `y=0`）；
   - 子物体 `FurnitureRoot`（空）：以后所有家具视图都挂这下面——**家具跟着房间根走，靠的就是这个父子关系**，不要用代码每帧去算世界坐标。
3. **材质**：`Assets` 下建 `M_Ghost.mat`，Shader 选 `Sprites/Default`（自带 `_Color`、混合开、不写深度，作为幽灵底材最省事）。
   > 想用 `Standard` 也行，但要手工设透明模式（`Rendering Mode = Transparent` + `_Mode` + 关键字 + 渲染队列），多 6 行且容易漏，今天不折腾。
4. **相机**：`Main Camera` 位置 `(0, 6, -6)`、旋转 `(40, 0, 0)`，方便斜俯视看格心。
5. **挂脚本**：`[Room]` 上挂 `RoomBootstrap`，把 `Floor`、`FurnitureRoot`、`Camera` 拖到对应字段。

> 场景里**不要**手摆任何家具。2.1 的「加家具不改场景」靠这一条成立，D2 继续遵守。

---

## 5. 文件 1：`PlacementMath`（纯函数，先写它，好测）

### 5.1 签名（照抄）

```csharp
namespace PetParty.Placement
{
    /// <summary>放置相关的纯数学：吸附、角度量化、档位换算。不碰场景对象，可在 EditMode 里跑。</summary>
    public static class PlacementMath
    {
        public const int ScaleCount = 3;          // 档位数：0=最小, 1=中, 2=最大
        public const float RotationStepDefault = 15f;

        /// <summary>把局部平面坐标吸附到格心：p' = floor(p/cell)*cell + cell/2。</summary>
        public static Vector2 SnapToCell(Vector2 localXZ, float cellSize);

        /// <summary>把角度量化到 step 的整数倍，并归一化到 [0,360)。</summary>
        public static float QuantizeRotation(float degrees, float step = RotationStepDefault);

        /// <summary>档位 → 缩放倍率：0 → min，ScaleCount-1 → max，中间线性。索引超界自动夹紧。</summary>
        public static float ScaleFactor(int scaleIndex, float scaleMin, float scaleMax);

        /// <summary>绕 Y 轴的旋转：视图唯一允许的旋转。</summary>
        public static Quaternion RotationY(float degrees);
    }
}
```

### 5.2 三个必须讲清的点

1. **`SnapToCell` 用 `Mathf.Floor` 不用 `(int)`**：`(int)` 是**向零截断**，`-0.2 → 0`，负坐标会吸附到错误的格子。`Mathf.Floor(-0.2f) = -1`，才是正确的格。
2. **`QuantizeRotation` 用 `Mathf.Round(x / step) * step` 再 `Mathf.Repeat(_, 360)`**：`Round` 是「取最近的档」，`Repeat` 把 `-15` 变 `345`、把 `375` 变 `15`，保证和 `Pose2` 的归一化口径一致（否则同一个朝向会存出两个值，撤销栈多记一步）。
3. **`ScaleFactor` 要夹紧索引**：`ScaleIndex` 是数据里来的（以后可能是恶意存档/同步过来的），`index = Mathf.Clamp(index, 0, ScaleCount-1)`，再 `Mathf.Lerp(min, max, index / (float)(ScaleCount-1))`。

### 5.3 5 条测试（`PlacementMathTests.cs`）

| # | 用例 | 断什么 |
|---|---|---|
| 1 | `SnapToCell_PositivePoint_LandsOnCellCenter` | `(0.23, 0.61)`，cell=0.5 → `(0.25, 0.75)` |
| 2 | `SnapToCell_NegativePoint_LandsOnCellCenter` | `(-0.23, -0.61)` → `(-0.25, -0.75)`（**这条专门抓 `(int)` 截断**） |
| 3 | `SnapToCell_OnCellLine_StaysConsistent` | `(0.5, 0.5)` → `(0.75, 0.75)`（格线属于右边那格，口径要固定） |
| 4 | `QuantizeRotation_WrapsAround` | `7 → 0`、`8 → 15`、`-7 → 0`、`-8 → 345` |
| 5 | `ScaleFactor_ClampsIndex` | `index=-1 → ScaleMin`、`index=99 → ScaleMax`、`index=1 → 中间值` |

写法沿用现有风格：`Assert` 带中文消息，一个用例只断一件事。

---

## 6. 文件 2：`RoomFrame`（房间空间）

### 6.1 签名

```csharp
namespace PetParty.Placement
{
    /// <summary>房间的空间基准：根节点 + 地面高度 + 网格尺寸 + 房间范围。局部坐标的唯一来源。</summary>
    public sealed class RoomFrame
    {
        public RoomFrame(Transform root, float groundY, float cellSize, Vector2 sizeXZ);

        public Transform Root { get; }
        public float GroundY { get; }      // 地面在「房间局部」里的高度（地板抬高就改它）
        public float CellSize { get; }
        public Vector2 SizeXZ { get; }     // 房间范围（局部 XZ，单位米），临时用于红绿判断

        /// <summary>局部 XZ + 局部高度 → 世界坐标。</summary>
        public Vector3 WorldFromLocal(Vector2 localXZ, float localY = 0f);

        /// <summary>世界坐标 → 局部 XZ（丢弃 Y）。</summary>
        public Vector2 LocalFromWorld(Vector3 world);

        /// <summary>临时：点是否在房间矩形内。D3 用真正的检查链替换。</summary>
        public bool Contains(Vector2 localXZ);
    }
}
```

### 6.2 两个必须讲清的点

1. **一切都走 `Transform` 的换算函数**，不要手写 `world - root.position`：房间根一旦有旋转，手减就错；`InverseTransformPoint` 还会顺带处理缩放。
2. **`WorldFromLocal` 里的 `localY` 默认 0 表示「贴地」**，落地时用 `GroundY + 0.01f` 这种小偏移可以避免和地板 z-fighting（幽灵专用，真家具视图不需要）。

---

## 7. 文件 3：`GroundPicker`（射线 × 平面）

### 7.1 签名

```csharp
namespace PetParty.Placement
{
    /// <summary>屏幕点 → 房间地面上的局部点。不做 Physics，只做一次射线与水平面求交。</summary>
    public sealed class GroundPicker
    {
        public GroundPicker(Camera camera, RoomFrame frame, float groundWorldY);

        /// <summary>屏幕坐标 → 房间局部 XZ。失败（射线平行/打到身后/数值非法）返回 false。</summary>
        public bool TryPick(Vector2 screenPos, out Vector2 localXZ);
    }
}
```

### 7.2 实现要点（公式照抄）

```csharp
Ray ray = _camera.ScreenPointToRay(screenPos);
Vector3 n = Vector3.up;                                  // 地面法线
Vector3 p0 = new Vector3(0f, _groundWorldY, 0f);         // 平面上一点
float denom = Vector3.Dot(n, ray.direction);             // 分母
if (Mathf.Abs(denom) < 1e-6f) return false;              // 平行 → 退化，必须早退
float t = Vector3.Dot(n, p0 - ray.origin) / denom;
if (t < 0f) return false;                                // 交点在身后（相机在地面下方/仰视）
Vector3 hit = ray.origin + ray.direction * t;
localXZ = _frame.LocalFromWorld(hit);
return true;
```

**四个必须做的判断，少一个就会污染数据**：

| 判断 | 少了会怎样 |
|---|---|
| `|denom| < 1e-6` 早退 | 相机平视地面时 `t = NaN/∞` → D1 的 `IsFinite` 抛异常（或更糟：写进房间） |
| `t < 0` 早退 | 相机在地面下方时，落点跑到房间「背面」，家具反着放 |
| `Mathf.Approximately`? 不用 | 这不是比相等，是比「够不够大」，用 `Mathf.Abs` + 阈值 |
| 返回 `false` 时调用方必须**不提交** | 幽灵停在原地、数据不动，而不是把 NaN 塞进去 |

> 也可以用 `new Plane(Vector3.up, p0).Raycast(ray, out float enter)`，但它的返回值语义（平行判定、负距离）在文档里不够明确，手写这 6 行更好调试、也更好讲。
> **正交相机**同样适用：`ScreenPointToRay` 对透视/正交都返回正确的射线。

---

## 8. 文件 4：`GhostView`（幽灵）

### 8.1 签名

```csharp
namespace PetParty.Placement
{
    /// <summary>幽灵预览：半透明、单独 Layer、无 Collider，颜色走 MaterialPropertyBlock。</summary>
    public sealed class GhostView : IDisposable
    {
        public GhostView(Transform parent, GameObject sourcePrefabOrNull, Material baseMaterial, int layer);

        public bool Visible { get; }
        public void Show(FurnitureDef def);                       // 按 def 尺寸初始化（缩放档位由 SetPose 决定）
        public void SetPose(Pose2 pose, float scaleFactor, bool valid);
        public void Hide();
        public void Dispose();
    }
}
```

### 8.2 实现要点

| 要点 | 做法 | 为什么 |
|---|---|---|
| 建对象 | 没有美术资源时：`GameObject.CreatePrimitive(PrimitiveType.Cube)`，`localScale = (sizeX*f, 0.02f, sizeZ*f)` | 一个压扁的方块 = 「占地轮廓」，最直观 |
| **去 Collider** | `if (go.TryGetComponent<Collider>(out var c)) Object.Destroy(c)` | `CreatePrimitive` 自带 BoxCollider；留着会挡住 D5 的选中射线 |
| **Layer 递归设置** | `foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;` | 只设根节点的话，有子网格时子物体还在 Default 层 |
| 半透明 | 用 `M_Ghost.mat`（`Sprites/Default`），`renderer.sharedMaterial = _baseMaterial` | **共享材质**，不要 `renderer.material` |
| 染色 | 复用 `MaterialPropertyBlock` + 缓存 `PropertyToID("_Color")` | 见 2.6 |
| 贴地 | `localPosition.y = groundY + 0.01f` | 避免和地板 z-fighting |
| 跟随 | `transform.SetParent(parent, false)`，之后只写 `localPosition/localRotation` | 父节点就是 `FurnitureRoot`，房间根一动，幽灵自动跟着 |
| 销毁 | `Dispose()` 里 `Object.Destroy(go)`（编辑器里 `DestroyImmediate` 由 Unity 处理，`Destroy` 在 EditMode 无效果但这里只会运行在 Play） | 避免泄漏 |

**红绿两色怎么定**：

```csharp
static readonly Color OkColor   = new Color(0.25f, 0.9f, 0.45f, 0.45f);
static readonly Color BadColor  = new Color(0.95f, 0.3f, 0.3f, 0.45f);
```

**注意 alpha 在 `Sprites/Default` 里是 `_Color.a` 直接参与混合的**，所以不要用 `new Color(..., 1f)` 再靠材质透明度，两处都设会互相覆盖。

### 8.3 「红绿即时」到底要即时到什么程度

- 每帧都可能变（鼠标一动，合法/非法就换）；
- 所以**只能在 `valid != _lastValid` 时才 `SetPropertyBlock`**，否则每帧写一次属性块，虽然不如 `new Material` 那么贵，但也是无谓的 CPU；
- 这一条写进 report 的「数据」段：**100 帧内静止不动时，染色调用 0 次**。

---

## 9. 文件 5：`PlacementPreviewer` + `RoomBootstrap`

### 9.1 一帧的数据流（照这个顺序写）

```
Update():
  1. 读输入        Input.GetMouseButton(0) / GetMouseButtonUp(0) / Q / E / 滚轮
  2. 拾取          GroundPicker.TryPick(mouse) → 失败则 Hide 幽灵并 return
  3. 吸附           PlacementMath.SnapToCell(local, CellSize)
  4. 量化角度       _rotDeg += 15 * (Q? -1 : E? +1 : 0)
  5. 组位姿         var pose = new Pose2(snapped.x, snapped.y, _rotDeg, _scaleIndex)
  6. 视图            ghost.Show(def) / ghost.SetPose(pose, factor, valid)
  7. 判定(临时)     valid = _frame.Contains(snapped)        ← D3 换成检查链
  8. 提交(只在松手)  if (valid && Input.GetMouseButtonUp(0)) Commit(pose)
```

### 9.2 签名

```csharp
namespace PetParty.Placement
{
    /// <summary>放置预览的临时驱动：输入 → 位姿 → 幽灵；松手才提交到 RoomModel。D5 会被状态机替换。</summary>
    public sealed class PlacementPreviewer : MonoBehaviour
    {
        [SerializeField] Camera _camera;
        [SerializeField] Transform _furnitureRoot;
        [SerializeField] float _groundY = 0f;
        [SerializeField] float _cellSize = 0.5f;
        [SerializeField] Vector2 _roomSizeXZ = new Vector2(10f, 10f);
        [SerializeField] Material _ghostMaterial;
        [SerializeField] int _ghostLayer = 8;
        [SerializeField] int _defId = 1001;

        public void Setup(IFurnitureDefSource defs, RoomModel room);
    }
}
```

**为什么是 `MonoBehaviour`**：它要读 `Input`、要每帧跑；`GroundPicker` / `GhostView` 是普通类，由它在 `Awake` 里 new 出来（**只 new 一次**，不要每帧）。

### 9.3 提交（D2 的临时版本）

```csharp
void Commit(Pose2 pose)
{
    var rec = new FurnitureRecord(_room.AllocateId(), _defId, 0, pose);
    _room.Add(rec);                       // 数据先写（失败会抛，不留下半截）
    SpawnPlaceholderView(rec);            // 再建视图（临时：一个 Cube，D5 换成真正的家具视图）
}
```

三个注意：

1. **先写数据、再建视图**：写失败（非法位姿/defId 不存在）就抛异常，视图不会出现「数据里没有的东西」。
2. **占位视图必须挂在 `FurnitureRoot` 下**，否则 2.2 的「房间根移动后跟随」不成立。
3. **这是临时实现**，report 里写清楚：「D2 用直连提交，D5 换成状态机 + 检查链」。不要让别人以为你已经做了 2.8。

### 9.4 `RoomBootstrap`（临时组合根）

```csharp
void Awake()
{
    Game.Init();                                    // 框架默认 provider（W5 才换）
    ConfigData.PreloadAsync(Game.Config, ok =>      // ← 生成的静态入口：一次预加载所有表
    {
        if (!ok || !ConfigData.IsReady) { Log.E("Placement", "配置预加载失败"); return; }
        var defs = new ConfigFurnitureDefSource();  // ← D1 的适配器，读 ConfigData.Furnitures
        _room = new RoomModel(defs);
        previewer.Setup(defs, _room);
    });
}
```

> **2026-12-10 配置管线变更**：启动从「`Game.PreloadConfig(表名数组)` + 适配器自己 `Load<FurnitureRow>`」改成了「`ConfigData.PreloadAsync(Game.Config)` 一次加载全部表 + 适配器直接读 `ConfigData.Furnitures`」。对你的代码只有一个影响：**适配器 `new` 的时候不再传 `Game.Config`，也不再指定表名** —— 表名清单由生成物 `ConfigData.TableNames` 维护，加新表只跑一次 `Rebuild All`。
>
> `Game.Init()` 仍然要在最前面调（它负责建 `ConfigService` 本身，`ConfigData` 只是往它上面取数）。

> `Game.Init()` 必须在 `Awake` 最前面、且只调一次（内部有重入保护，但重复调会 W 一条日志）。
> 回调可能同步也可能异步，**不要在 `Awake` 里假设 `_room` 已经就绪**，所有依赖它的代码放在回调里或判空。

---

## 10. 测试：5 条 `PlacementMathTests`

只有纯数学能测；`GhostView` / `GroundPicker` 属于「要看画面」的部分，靠录屏验收（2.3/2.4 的证据本来就是录屏）。

跑完是 **55 + 5 = 60**：

```powershell
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "D:\PetParty\PetParty" -runTests -testPlatform EditMode `
  -testResults "D:\PetParty\PetParty\Docs\media\editmode-results.xml" `
  -logFile "D:\PetParty\PetParty\Docs\media\unity-test.log"
```

> 别加 `-quit`；跑前退出编辑器；跑完确认 `total="60" passed="60"`。

---

## 11. 常见坑（按「症状 → 原因」排）

| 症状 | 原因 | 处理 |
|---|---|---|
| 幽灵永远在格线上，不在格心 | 忘了 `+ cell/2`，或对 `Round` 结果又加了半格 | 只用 `Floor` + 半格 |
| 负坐标那边吸附到相邻格 | 用了 `(int)` 截断 | `Mathf.Floor` |
| 相机一压低，家具飞到天边 / 控制台刷「位姿非法」异常 | 射线与地面平行，`denom≈0` | 7.2 的早退 |
| 幽灵点不中、鼠标被自己挡住 | `CreatePrimitive` 自带的 BoxCollider 没删 | `Destroy(GetComponent<Collider>())` |
| 幽灵颜色不变 | 建了 MPB 但没 `SetPropertyBlock`，或属性名写错（URP 是 `_BaseColor`） | 用 `PropertyToID` + 先在小 cube 上试 |
| 幽灵变黑/发粉 | 材质是 `Standard` 但没配透明模式 | 换 `Sprites/Default` |
| 幽灵一帧有一帧没有（闪烁） | 幽灵和地板同高，z-fighting | `+0.01f` 抬高 |
| 移动很快时幽灵「拖影」 | 给位置加了 `Lerp` | 直接赋值 |
| 房间根一转，家具位置全错 | 拾取时用了世界坐标直接当局部 | `InverseTransformPoint` |
| 旋转 8° 和 7° 存成两个值 | 量化后没 `Repeat(_, 360)` | `QuantizeRotation` 里统一 |
| 采样到 UI 上的鼠标也算放置 | UI 遮挡没判 | 今天先不管（W4 和 UI 一起做），report 里记为已知问题 |
| 松开鼠标放了两件 | 用了 `GetMouseButton` 而不是 `GetMouseButtonUp` | 提交只在 `Up` |

---

## 12. 验收对照与证据

### 12.1 2.2 / 2.3 / 2.4 怎么满足

| 06 项 | 通过标准 | 这一天怎么满足 |
|---|---|---|
| 2.2 位姿 | 只绕 Y；缩放走档位；房间根移动/旋转后家具跟随 | `Pose2.RotY` 只喂给 `Quaternion.Euler(0,y,0)`；`ScaleIndex`→`ScaleFactor`；视图全部 parent 到 `FurnitureRoot` |
| 2.3 幽灵 | 无 Collider、单独 Layer、MPB、红绿即时 | `GhostView` 四件事逐条做；截代码图证明没有 `new Material` |
| 2.4 拾取 | 屏幕射线 + 地面平面；任意角度正确；吸附无抖 | `GroundPicker` 手写求交 + `SnapToCell` + 不插值 |

### 12.2 证据（放 `Docs/media/`，命名照 06 §12）

| 文件 | 内容 |
|---|---|
| `w2-d2-ghost.mp4` | 幽灵半透明跟随；红绿切换；鼠标在房间外时变红或隐藏；**末尾停在 Inspector 上展示 Layer=Ghost、组件列表里没有 Collider** |
| `w2-d2-pick.mp4` | 三个相机角度（斜俯视 40°、低角度 15°、近水平 5°）各放一件，落点都在格心；快速横扫不抖；最后一帧 `RoomRoot` 旋转 30°/位移后家具仍贴合 |
| `w2-d2-mpb.png` | `GhostView` 里 MPB 那几行代码截图（证明没有 `new Material`） |

### 12.3 自查清单（交之前逐条打勾）

- [ ] `Pose2` 只带 XZ + RotY + ScaleIndex，没有 `localScale` 字段
- [ ] 幽灵 `Layer = Ghost(8)`，层级里每个子物体都是，且**没有 Collider**
- [ ] 颜色只用 MPB（`PropertyToID` 缓存 + 复用实例），代码里搜不到 `new Material` / `.material`
- [ ] 射线求交处理了「平行」和「t<0」两种退化
- [ ] 全部 `InverseTransformPoint/TransformPoint`，没有手算世界坐标
- [ ] 幽灵位置每帧直接赋值，没有 `Lerp`
- [ ] 松手才 `RoomModel.Add`；点击期间 `Version` 不变（可以打印验证）
- [ ] `PlacementMath` 5 条测试绿，全量 60/60
- [ ] 场景里没有手摆家具（只有 `[Room]/Floor` 和代码生成的占位方块）
- [ ] `w2-report.md` 里写清「D2 是临时直连提交，D5 换状态机」

---

## 13. 卡住了怎么分诊

| 症状 | 先看 | 大概率原因 |
|---|---|---|
| 编译不过：找不到 `FurnitureDef` | §3 | `GhostView` 之类放进了 `Scripts/` 却引用了 Gameplay 的东西，或反过来 |
| `Game.Init` 之后 `Game.Config` 为 null | §9.4 | 没在 `Awake` 里调，或调了两次被忽略但第一次在别的脚本里失败 |
| `ConfigFurnitureDefSource` 返回 0 条 | D1 §6.3 | 适配器还没写实，或 CSV 没构建 |
| 幽灵贴地但穿进地板 | §8.2 | `GroundY` 没算地板厚度 / 没加 0.01 |
| 落点在低角度时偏 | §7.2 | 用了 `Physics.Raycast` 打到别的碰撞体，或没处理平行 |
| 鼠标一动就报 `InvalidOperationException` | §7.2 / D1 §7.2 | 求交失败却提交了；先 `if (!ok) return;` |
| 测试数还是 55 | — | `PlacementMathTests.cs` 没放进 `Tests/EditMode/` |

---

## 附录 A：关键片段伪代码（先自己写，卡 30 分钟再看）

<details>
<summary>展开</summary>

```csharp
// PlacementMath.SnapToCell
public static Vector2 SnapToCell(Vector2 localXZ, float cellSize)
{
    float half = cellSize * 0.5f;
    return new Vector2(
        Mathf.Floor(localXZ.x / cellSize) * cellSize + half,
        Mathf.Floor(localXZ.y / cellSize) * cellSize + half);
}

// PlacementMath.QuantizeRotation
public static float QuantizeRotation(float degrees, float step = RotationStepDefault)
{
    return Mathf.Repeat(Mathf.Round(degrees / step) * step, 360f);
}

// PlacementMath.ScaleFactor
public static float ScaleFactor(int scaleIndex, float scaleMin, float scaleMax)
{
    int i = Mathf.Clamp(scaleIndex, 0, ScaleCount - 1);
    return Mathf.Lerp(scaleMin, scaleMax, i / (float)(ScaleCount - 1));
}

// RoomFrame
public Vector3 WorldFromLocal(Vector2 localXZ, float localY = 0f)
    => Root.TransformPoint(new Vector3(localXZ.x, GroundY + localY, localXZ.y));

public Vector2 LocalFromWorld(Vector3 world)
{
    Vector3 local = Root.InverseTransformPoint(world);
    return new Vector2(local.x, local.z);
}

public bool Contains(Vector2 p)
    => Mathf.Abs(p.x) <= SizeXZ.x * 0.5f && Mathf.Abs(p.y) <= SizeXZ.y * 0.5f;

// GhostView 里染色（核心 6 行）
static readonly int ColorId = Shader.PropertyToID("_Color");
readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();

void ApplyColor(Color c, bool valid)
{
    if (valid == _lastValid && !_firstApply) return;   // 只在变化时写
    _lastValid = valid;
    _firstApply = false;
    _mpb.SetColor(ColorId, c);
    _renderer.SetPropertyBlock(_mpb);
}
```

</details>

---

## 附录 B：这一天的 4 个面试问题（W2 过关问题的一部分）

1. **为什么拾取不用 `Physics.Raycast`？** → 家具可能无 Collider、层/排序不可控；数学平面求交零依赖、任意角度精确（对应 R1）。
2. **为什么幽灵用 `MaterialPropertyBlock` 而不是 `new Material`？** → 不复制材质、不打断合批、零 GC；`material` 会 instantiate，`sharedMaterial` 会改到别人（对应 R3）。
3. **为什么吸附用 `floor` 而不是 `Round`，为什么不能 `Lerp`？** → 格线对齐口径稳定；插值会造成跟随延迟，视觉上是「飘」而不是「吸附」。
4. **为什么缩放存档位不存倍率？** → 倍率是派生数据（R5）；连续缩放会让 OBB/空间索引每帧重算，还会带来同步漂移。

---

*本文件是 W2-D2 的施工图。卡住先看 §13 分诊表，再翻附录 A。*
