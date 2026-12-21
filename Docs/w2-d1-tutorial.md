# W2-D1 教程 · 数据层：Pose2 / FurnitureRecord / FurnitureDef / RoomModel

> 适用：`D:\PetParty\PetParty`（Unity 2022.3.42f1c1，内置管线，Reflex）
> 对应验收：`Docs/06-acceptance.md` **2.1 数据分层** + 通用项 G1–G6
> 预计工时：**3h**（概念 20min → 四个文件 2h → 5 条测试 40min）
> 交付口径：全量 EditMode 测试全绿、`failed="0"`（**条数见下行数字口径**）
> **数字口径**：`55` 是 2026-12-10 13:43 的实测基线（45 W1 + 5 ConfigData + 5 `RoomModelTests`）。你后来又加了 `SetPose_InvalidPose_Rejected`，所以预期是 **56**（若把 `ConfigFurnitureDefSource_MapsWall` 写实则 57）。**以你实际跑出来的 XML 为准**，下文所有 `55/55` 按这个口径 +1。
>
> **2026-12-10 配置管线变更（必读）**：生成物新增了 `Assets/Config/Generated/ConfigData.cs` —— 全部表的静态入口，启动时一次 `ConfigData.PreloadAsync` 建好字典，业务直接 `ConfigData.GetFurniture(id)` / `ConfigData.Furnitures`。**业务侧不再自己 `Load<FurnitureRow>` + 建字典**，所以 §6.3 的适配器签名和附录 A 都跟着改了。

---

## 0. 一句话目标

> **让「一个房间」在内存里可以被完整描述，而且只靠数据——场景里一件手摆的家具都没有。**

做完这一天，你应该能：用代码创建 100 件家具、改它们的位姿、删掉它们，并且每一件都能从 `RoomModel` 查出「它是什么、在哪、朝哪、多大」。**不做任何画面**（幽灵、拾取、网格吸附都是 D2 的事）。

**验收判据（2.1 原文）**：`FurnitureDef / Record / RoomModel` 三层职责清晰；加家具不改场景。

---

## 1. 开工前的 5 分钟检查

| 检查项 | 怎么做 | 不通过会怎样 |
|---|---|---|
| 生成物在 | `Assets/Config/Generated/{FurnitureRow,ConfigData}.cs` 都存在；行类含 `SizeX/SizeZ/Placement/CanRotate/Kind` | 没有就先跑 `PetParty/Config/Rebuild All` |
| 表数据在 | `Assets/Config/furniture.csv` 有 5 行（1001–1005） | 缺表则 `ConfigFurnitureDefSource` 拿到空字典 |
| 程序集方向 | `PetParty.Config.Generated` → 引用 `PetParty.Scripts`（**单向**） | 见第 3 节，方向错了编译不过 |
| 测试能跑 | 先跑一次全量，确认当前是 **55/55** | 基线不干净，加完 5 条后分不清是谁挂的 |
| 编码 | 新文件全部 **UTF-8 无 BOM**（Unity 对 BOM 敏感） | 中文注释变乱码 |

跑测试的命令（后面第 9 节还会细说）：

```powershell
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "D:\PetParty\PetParty" -runTests -testPlatform EditMode `
  -testResults "D:\PetParty\PetParty\Docs\media\editmode-results.xml" `
  -logFile "D:\PetParty\PetParty\Docs\media\unity-test.log"
```

> ⚠️ **别加 `-quit`**（会在跑测试前退出），**先退出 Unity 编辑器**（工程锁冲突）。

---

## 2. 先懂这 6 个概念（D1 的全部理论）

### 2.1 为什么必须分三层？

家具这件事有三个不同的「真相」，混在一起就会互相打架：

| 层 | 回答什么问题 | 变化频率 | 例子 |
|---|---|---|---|
| **FurnitureDef（静态定义）** | 「这种家具**是**什么」 | 几乎不变（跟版本走） | 衣柜：占地 1.0×0.6、只能放地上、可旋转 |
| **FurnitureRecord（运行时记录）** | 「房间里**有**哪一件」 | 玩家一操作就变 | 第 7 号衣柜，在 (2.5, 3.0)，朝 90° |
| **RoomModel（房间容器）** | 「现在房间长什么样」 | 同上，且要能存能同步 | 共 100 件，版本号 37 |

**反例**：把尺寸写进 Record（每件家具都存一份 1.0×0.6）→ 策划改配置，老存档里的一千件家具全还是旧尺寸；**派生数据存了就会有两套真相**。这正是红牌 R5。

**一句话**：Def 是「类型」，Record 是「实例」，RoomModel 是「实例的集合 + 版本」。

---

### 2.2 为什么 `Pose2` 用 `struct`？

| 维度 | struct（值语义） | class（引用语义） |
|---|---|---|
| 内存 | 内联在 Record 里，零额外分配 | 每次 new 一个对象，GC 压力 |
| 复制 | `var b = a;` 是完整拷贝，互不影响 | 两个变量指向同一个对象，改一个另一个也变 |
| 相等 | 需要自己实现比较 | 默认比引用（永远不等） |
| 装箱风险 | 赋给 `object` / 非泛型接口会装箱 | 无 |

**结论**：位姿是 3 个数字（x、z、角度）+ 1 个档位，天然是值。用 `readonly struct` 保证「传出去也改不坏」。

> **追问准备**：为什么加 `readonly`？→ 防止 `record.Pose.RotY = 90` 这种「改了副本以为改了原件」的 bug，编译器直接拦住。

---

### 2.3 为什么 `FurnitureRecord` **不放 Transform**？

因为「数据」和「表现」必须能分开。存档要序列化 Record，而 `Transform` 是场景对象、不能存、不能跨端同步、读档时还不存在。

**正确关系**：`Record`（数据）→ 视图层根据它创建/更新 GameObject（W2-D2 的事）。
**反例**：Record 持 `Transform` → 读档时必须先有场景对象 → 数据层依赖表现层 → 测试写不了、服务器同步不了。

---

### 2.4 为什么字典的 key 用 `instanceId` 而不是 `defId`？

房间里有 **3 把一样的椅子**，`defId` 都是 1005；只有 `instanceId`（1、2、3）能区分「我搬的是哪一把」。

| id | 含义 | 谁分配 | 生命周期 |
|---|---|---|---|
| `DefId` | 家具类型，查配置用 | 策划表 | 跨玩家、跨存档都一样 |
| `InstanceId` | 房间内实例编号 | 运行时分配（本类 `AllocateId`） | 只在这次房间数据里唯一 |

**反例**：用 defId 当 key → 放第二把同款椅子就把第一把覆盖了。

---

### 2.5 为什么要有 `Version`？

W3 的命令层、W7 的增量同步都要回答「**这份数据变了没有、变了几次**」。有版本号才能：

- 撤销/重做时判断「数据是否已回滚到位」；
- 同步时判断「客户端是不是落后了」；
- 缓存视图时判断「要不要重建」。

**规则**：**任何一次成功的写操作 = `Version + 1`**；失败（重复 id、找不到、位姿没变）**不涨版本**。

---

### 2.6 为什么事件用 `readonly struct` + 只读视图？

- `readonly struct` 事件 → 泛型 `Action<T>` 传值不装箱，零 GC（和 M0 的 `GameEvents` 一致）；
- `Records` 暴露 `IReadOnlyDictionary` → 外部拿不到 `Dictionary` 的增删方法，**只能通过 `Add/Remove/SetPose` 改数据**，否则版本号和事件就漏了。

**反例**：直接把 `Dictionary` 暴露出去，某处 `room.Records.Remove(id)` → 数据变了但没人收到 `Removed` 事件，视图层留了个鬼影。

---

## 3. 目录与程序集（**这里和原计划有一处修正，先看**）

### 3.1 依赖方向决定了代码放哪

```
PetParty.Config.Generated  ──引用──▶  PetParty.Scripts
        （生成的 FurnitureRow / ConfigData）    （IConfigRow / ConfigService）
```

`PetParty.Scripts` **不能**反过来引用 `PetParty.Config.Generated`（会形成循环，Unity 直接报错）。
所以「把 `FurnitureRow` 转成 `FurnitureDef`」这个**适配器**只能放在一个能同时看到两边的新程序集里。

> 原计划写的是 `Scripts/Placement/FurnitureDef.cs // 含 ConfigFurnitureDefSource`，按现有 asmdef 会编译失败。**修正为**：数据类留在 `Scripts/Placement/`，适配器放 `PetParty.Gameplay`。
> 这是「分层不是口号，是编译期约束」最好的例子，写进 `w2-report.md` 可以加分。

### 3.2 新建两个东西

**① 目录**：`Assets/Gameplay/`

**② `Assets/Gameplay/PetParty.Gameplay.asmdef`**（照抄，别改 GUID）：

```json
{
    "name": "PetParty.Gameplay",
    "rootNamespace": "PetParty.Placement",
    "references": [
        "PetParty.Scripts",
        "PetParty.Config.Generated"
    ],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": false
}
```

**③ 测试程序集**：在 `Assets/Tests/EditMode/PetParty.Tests.EditMode.asmdef` 的 `references` 里加一行 `"PetParty.Gameplay"`（原有的别删）。

### 3.3 最终文件清单

```
Assets/Scripts/Placement/        ← 纯数据，不依赖生成物
    Pose2.cs
    FurnitureRecord.cs
    FurnitureDef.cs        （含 IFurnitureDefSource 接口）
    RoomModel.cs           （含 RoomChange / RoomChangeKind）

Assets/Gameplay/                 ← 唯一同时看到 Scripts + Generated 的地方
    ConfigFurnitureDefSource.cs
    PetParty.Gameplay.asmdef

Assets/Tests/EditMode/
    RoomModelTests.cs      ← 5 条测试
```

命名空间统一用 `PetParty.Placement`（程序集边界不影响命名空间，但**目录结构要能一眼看出依赖**）。

### 3.4 为什么目录叫 `Scripts`？

**因为 `PetParty.Scripts.asmdef` 就在那个目录里**——asmdef 的作用域是「它所在目录 + 它的所有子目录」。新文件想进 `PetParty.Scripts` 这个程序集，就只能放在 `Scripts/` 下面。

| 目录 | 程序集 | 说明 |
|---|---|---|
| `Scripts/` | `PetParty.Scripts` | 会打进 Player 的代码；现有 8 个子目录（Config/Core/Diagnostics/Events/Pool/Res/Timing/UI）都在这 |
| `Config/Generated/` | `PetParty.Config.Generated` | 生成物，单向引用 `Scripts` |
| `Editor/` | `PetParty.Editor` | 编辑器专用，靠 asmdef 的 `includePlatforms: ["Editor"]` 实现 |
| `Gameplay/` | `PetParty.Gameplay` | 新加：唯一同时看到 Scripts + Generated 的适配层 |
| `Tests/EditMode/` | `PetParty.Tests.EditMode` | 测试专用 |

**两个容易搞混的点**：

1. **`Scripts` 不是 Unity 的魔法目录**。真正有魔法的是 `Editor`、`Resources`、`StreamingAssets`、`Plugins`、`Gizmos` 这些；`Scripts` 只是最直白的命名——意思是「这份代码是 Player 的运行时逻辑」。叫 `Runtime`、`Code`、`Framework` 都能跑，**关键是 asmdef 放在哪个目录**。
2. **放错地方的后果不是"不好看"，是编译不过**：`Assets/Placement/` 不在任何 asmdef 子树里 → 会掉进兜底的 `Assembly-CSharp`；而 asmdef 程序集**不能引用** `Assembly-CSharp`，于是 `PetParty.Tests.EditMode` 根本看不到你的类，5 条测试直接编译失败。

> **口诀**：新文件放哪 = 它该属于哪个程序集 = 去那个 asmdef 所在的目录下面建。

> **2026-12-09 结构重构**：`Assets/RoomKit/Runtime/` → `Assets/Scripts/`，`Assets/RoomKit/<X>/` → `Assets/<X>/`；程序集 `RoomKit.*` → `PetParty.*`；命名空间 `RoomKit.*` → `PetParty.*`。上表的路径已是重构后的。

---

## 4. 文件 1：`Pose2`（位姿）

### 4.1 规格

| 成员 | 类型 | 含义 | 约束 |
|---|---|---|---|
| `Pos` | `Vector2` | 房间**局部**平面坐标，`Pos.x` = X 轴、`Pos.y` = **Z 轴** | 不是世界坐标 |
| `RotY` | `float` | 绕 Y 轴角度（**度**，不是弧度） | 规范到 `[0,360)` |
| `ScaleIndex` | `int` | 缩放档位（0 起） | 不做连续缩放 |

> **为什么 `Pos.y` 存的是 Z？** 用 `Vector2` 是为了借它的数学函数（距离、加减）。**但语义上它是水平面**——所以额外提供 `X`/`Z` 两个只读属性，写代码时一律用 `X`/`Z`，不要直接摸 `Pos.y`，否则三个月后你自己都会看错。

### 4.2 必须实现

```csharp
public readonly struct Pose2
{
    public readonly Vector2 Pos;
    public readonly float RotY;
    public readonly int ScaleIndex;

    public float X { get; }   // => Pos.x
    public float Z { get; }   // => Pos.y

    public Pose2(float x, float z, float rotY, int scaleIndex);
    public Pose2(Vector2 pos, float rotY, int scaleIndex);

    /// <summary>浮点友好比较： |Δx|、|Δz|、|Δrot| 都 ≤ eps 且档位相同。</summary>
    public bool Approximately(Pose2 other, float eps = 1e-4f);

    public override string ToString();  // (x=2.50, z=3.00, rot=90.0°, scale=1)
}
```

### 4.3 三个必须讲清的点

1. **构造函数里归一化角度**：`rotY = Mathf.Repeat(rotY, 360f)`，否则 720° 和 0° 会被判成不同位姿，撤销栈会多记一步。
2. **`Approximately` 不要用 `==`**：浮点误差会让「没动」被当成「动了」→ `Version` 白涨、事件白发。`Vector2` 的距离比较也用分量差，不用 `Vector2.Distance`（开方没必要）。
3. **不要加 `[Serializable]` 就以为能存**：存档（W3）会用自己的一段紧凑格式，`[Serializable]` + `JsonUtility` 存 `Vector2` 在跨版本迁移时是坑。D1 不加。

---

## 5. 文件 2：`FurnitureRecord`（实例记录）

### 5.1 规格

```csharp
public readonly struct FurnitureRecord
{
    public readonly int Id;        // instanceId，房间内唯一
    public readonly int DefId;     // 指向 FurnitureDef.Id
    public readonly int FormIndex; // 形态编号；D1 恒为 0，W7 变形时才有意义
    public readonly Pose2 Pose;

    public FurnitureRecord(int id, int defId, int formIndex, Pose2 pose);

    /// <summary>换位姿：返回一条新记录（struct 不可变，别想原地改）。</summary>
    public FurnitureRecord WithPose(Pose2 pose);

    public override string ToString();  // #7 def=1001 form=0 (x=2.50, z=3.00, rot=90.0°, scale=1)
}
```

### 5.2 为什么是 `readonly struct`

| 选择 | 结果 |
|---|---|
| `class` | 1000 件 = 1000 个堆对象；每次改位姿还要考虑「谁还持有这个引用」 |
| `struct`（可变） | 存进 `Dictionary` 后改字段 = 改了副本，字典里还是旧的（经典 bug） |
| **`readonly struct`** | 改位姿必须 `WithPose` 造新的 → 字典里显式替换 → 行为可预测 |

**追问准备**：1000 件家具，`Dictionary<int, FurnitureRecord>` 大概占多少？
→ 一条记录 = 4 个 int（16B）+ 2 个 float（8B）≈ 24B，加字典桶与对齐约 40–60B/件，1000 件约 **50KB 级**（W3 存档体积目标的量级就来自这里）。

---

## 6. 文件 3：`FurnitureDef` + `IFurnitureDefSource` + `ConfigFurnitureDefSource`

### 6.1 `FurnitureDef`（静态定义，放 Scripts）

```csharp
public enum FurniturePlacement { Floor, Wall }

public sealed class FurnitureDef
{
    public int Id;
    public string Name;
    public float SizeX;          // 占地宽（X 方向）
    public float SizeZ;          // 占地深（Z 方向）
    public float ScaleMin;       // 缩放下限
    public float ScaleMax;       // 缩放上限
    public FurniturePlacement Placement;
    public bool CanRotate;
    public string Kind;          // 暂存字符串；等 W2.7 检查链需要时再升枚举

    public FurnitureDef(int id, string name, float sizeX, float sizeZ,
                        float scaleMin, float scaleMax,
                        FurniturePlacement placement, bool canRotate, string kind);
}
```

> **为什么 Def 用 `class` 而不是 struct？** 它是「共享的静态定义」，1000 件家具共享 5 个 Def 实例；用 class 让「引用共享」这件事显式化，也方便以后加方法（`GetFootprint()`）。

### 6.2 `IFurnitureDefSource`（查表接口，放 Scripts）

```csharp
public interface IFurnitureDefSource
{
    bool TryGet(int defId, out FurnitureDef def);
    IReadOnlyCollection<FurnitureDef> All { get; }
}
```

> **为什么要有这层接口？** 让 `RoomModel` 只依赖「能查到 Def」这件事，而不依赖配置系统。测试里塞一个 `FakeDefSource` 就能跑，不需要 Unity 资源、不需要文件。

### 6.3 `ConfigFurnitureDefSource`（适配器，放 Gameplay）

```csharp
public sealed class ConfigFurnitureDefSource : IFurnitureDefSource
{
    readonly Dictionary<int, FurnitureDef> _defs;

    /// <summary>从生成的 ConfigData 取 furniture 表并映射；未就绪或非法行 Log.E 后跳过，不影响其他行。</summary>
    public ConfigFurnitureDefSource();

    public bool TryGet(int defId, out FurnitureDef def);
    public IReadOnlyCollection<FurnitureDef> All { get; }
}
```

> **⚠️ 2026-12-10 起，取数方式变了 —— 构造函数不再接 `ConfigService`。**
> 以前是「适配器自己 `config.Load<FurnitureRow>("furniture")` 再遍历」；现在 `ConfigData.PreloadAsync/Init` 在启动时已经把整表字典建好了，适配器只做两件事：**从 `ConfigData.Furnitures` 读行**、**校验 + 映射成 `FurnitureDef`**。
> 三个好处，正好对上你的架构原则：
> 1. **少一个依赖**：`ConfigFurnitureDefSource` 不再需要 `ConfigService`，启动顺序也从「先 Load 再 new」变成「先 `ConfigData.Init` 再 new」；
> 2. **字典只建一次**：以前每 new 一个适配器就重建一份 `Dictionary<int, FurnitureRow>`，现在复用 `ConfigData` 里那份；
> 3. **测试更好造**：测适配器时只 `ConfigData.Init(new ConfigService(假 source))`，不用把 `ConfigService` 传进构造函数。
>
> 实现时开头先判一次 `ConfigData.IsReady`：没就绪就 `Log.E("Placement", "配置未就绪，家具定义为空")` 并直接返回（留空表），**不要抛** —— 启动失败应该在配置层报，不该让房间层跟着崩。

**映射规则表**（照这个写，一条都不能少；`row` = `ConfigData.Furnitures` 里的一行）：

| 配置列 | 目标字段 | 规则 | 不合法时 |
|---|---|---|---|
| `id` | `Id` | ≤ 0 非法 | 跳过 |
| `name` | `Name` | 空则用 `"#" + id` 兜底 | 不跳过 |
| `sizeX` / `sizeZ` | `SizeX` / `SizeZ` | 必须 > 0 | 跳过 |
| `scaleMin` / `scaleMax` | `ScaleMin` / `ScaleMax` | 必须 `0 < min ≤ max` | 跳过 |
| `placement` | `Placement` | `"floor"` → Floor，`"wall"` → Wall（`Trim()` + 忽略大小写） | 跳过 |
| `canRotate` | `CanRotate` | 直接取 | — |
| `kind` | `Kind` | 直接取字符串（`row.Kind.ToString()`，它是生成枚举） | — |

**关键约定**：

1. **`placement` 的字符串来自 CSV，可能大小写不一致、可能带空格** → 用 `StringComparison.OrdinalIgnoreCase` + `Trim()`；**不要** `Enum.Parse` 硬转，会抛 `ArgumentException` 把整个房间带崩。
2. **失败处理是「记录 + 跳过」，不是抛异常**：一行配错不应该让游戏起不来；但必须 `Log.E("Placement", $"家具 {row.Id} 配置非法：{reason}，已跳过")`，否则策划永远不知道。
3. **`_defs` 用 `OrdinalIgnoreCase`？不需要**，id 是 int。

---

## 7. 文件 4：`RoomModel`（房间容器）—— D1 的核心

### 7.1 对外 API（照抄签名）

```csharp
public enum RoomChangeKind { Added, Removed, PoseChanged }

public readonly struct RoomChange
{
    public readonly RoomChangeKind Kind;
    public readonly int InstanceId;
    public readonly FurnitureRecord Record;   // Removed 时为被删记录的快照
}

public sealed class RoomModel
{
    public RoomModel(IFurnitureDefSource defs);

    public IFurnitureDefSource Defs { get; }
    public int Count { get; }
    public int Version { get; }
    public IReadOnlyDictionary<int, FurnitureRecord> Records { get; }

    public event Action<RoomChange> Changed;

    public int AllocateId();                              // 单调递增，从 1 开始
    public bool TryGet(int instanceId, out FurnitureRecord record);
    public bool Contains(int instanceId);

    public void Add(FurnitureRecord record);              // 失败抛 InvalidOperationException
    public bool Remove(int instanceId);                   // 不存在返回 false
    public bool SetPose(int instanceId, Pose2 pose);      // 不存在或位姿没变返回 false
}
```

### 7.2 行为契约（**表里的每一行都会被验**）

| 操作 | 成功条件 | 成功后 | 失败时 |
|---|---|---|---|
| `Add` | ① `Id > 0` ② 不重复 ③ `Defs` 里有 `DefId` ④ 位姿数值有限（非 NaN/Inf） | 写入 → `Version+1` → `Changed(Added)` | 抛 `InvalidOperationException`，**状态完全不变**（先校验后写入） |
| `Remove` | 记录存在 | 删除 → `Version+1` → `Changed(Removed)` | 返回 `false`，不涨版本、不发事件 |
| `SetPose` | ① 记录存在 ② `!Pose.Approximately(newPose)` | 替换记录 → `Version+1` → `Changed(PoseChanged)` | 返回 `false`，不涨版本、不发事件 |
| `AllocateId` | 总是成功 | 返回 `_nextId++` | — |

### 7.3 实现要点（六条，按顺序做）

1. **先校验、后写入**。顺序错了（先写字典再校验）会出现「抛异常了但数据脏了」——W3 的撤销栈会因此错位。
2. **`Version++` 只在成功分支**。`SetPose` 到位姿没变的分支时直接 `return false`，别涨版本（否则 W3 的 `200 步撤销逐字段一致` 会被「无意义版本」破坏）。
3. **事件在状态更新之后抛**，参数里带上「变更后的记录」。订阅方（视图层）拿到就能直接同步。
4. **`Records` 返回只读视图**：可以直接 `return _records;`（`Dictionary` 实现了 `IReadOnlyDictionary`），但**字段声明成 `IReadOnlyDictionary` 返回**，别让调用方强转。
5. **`AllocateId` 要能从存档恢复**：加一个 `internal void EnsureNextIdAbove(int value)` 或读档时 `_nextId = Math.Max(_nextId, maxId + 1)`，否则读档后再放新家具会和旧 id 撞。
6. **不要加 `lock`、不要每帧遍历**。D1 单线程，写清楚「只在主线程调用」即可。

### 7.4 伪代码（照着翻译成 C#）

```
Add(record):
    if record.Id <= 0:                      throw
    if _records.ContainsKey(record.Id):     throw
    if !Defs.TryGet(record.DefId, out _):   throw
    if !IsFinite(record.Pose):              throw
    _records.Add(record.Id, record)
    Version += 1
    Changed?.Invoke(new RoomChange(Added, record.Id, record))
    if record.Id >= _nextId: _nextId = record.Id + 1

Remove(id):
    if !_records.TryGetValue(id, out rec): return false
    _records.Remove(id)
    Version += 1
    Changed?.Invoke(new RoomChange(Removed, id, rec))
    return true

SetPose(id, pose):
    if !_records.TryGetValue(id, out rec): return false
    if rec.Pose.Approximately(pose):       return false
    var updated = rec.WithPose(pose)
    _records[id] = updated
    Version += 1
    Changed?.Invoke(new RoomChange(PoseChanged, id, updated))
    return true
```

---

## 8. 五条测试（`RoomModelTests.cs`）

### 8.1 公共夹具

```csharp
[TestFixture]
public class RoomModelTests
{
    // 测试用 Def 源：只认 3 个 id，够跑全部用例
    sealed class FakeDefSource : IFurnitureDefSource
    {
        readonly Dictionary<int, FurnitureDef> _defs = new();
        public FakeDefSource(params int[] ids) { foreach (var id in ids) _defs[id] = NewDef(id); }
        static FurnitureDef NewDef(int id) =>
            new FurnitureDef(id, "def-" + id, 1f, 1f, 0.5f, 2f, FurniturePlacement.Floor, true, "Decor");
        public bool TryGet(int defId, out FurnitureDef def) => _defs.TryGetValue(defId, out def);
        public IReadOnlyCollection<FurnitureDef> All => _defs.Values;
    }

    static FurnitureRecord Rec(int id, int defId = 1, float x = 0f, float z = 0f, float rot = 0f, int scale = 0)
        => new FurnitureRecord(id, defId, 0, new Pose2(x, z, rot, scale));
}
```

### 8.2 五条用例（一条都不能少，命名照这个）

| # | 用例 | 断什么 | 常见错误 |
|---|---|---|---|
| 1 | `Add_100Records_CountIs100` | 循环 100 次 `Add(Rec(AllocateId()))` → `Count==100`，且 `AllocateId` 返回的 id 互不相同 | 直接用 `Records.Count` 断言却写成 `Version` |
| 2 | `Add_DuplicateId_Throws` | 同 id 加两次 → `Assert.Throws<InvalidOperationException>`，且 `Count` 仍是 1、`Version` 仍是 1 | 只断言抛异常，不断言「状态没脏」 |
| 3 | `SetPose_RaisesChangedAndBumpsVersion` | 加一件（Version=1）→ `SetPose` 新位姿 → `Version==2`，`TryGet` 拿到的 Pose 是新的 | 用 `==` 比 Pose（浮点）→ 用 `Approximately` |
| 4 | `Remove_ThenTryGet_ReturnsFalse` | `Remove(id)` 返回 true → `TryGet` false → `Count==0` → 再 `Remove` 一次返回 false | 忘了第二次 Remove 也要是 false |
| 5 | `Changed_FiresOnce_ForEachOperation` | 订阅计数：`Add` → `SetPose` → `Remove`，共 3 次回调，`Kind` 依次是 `Added/PoseChanged/Removed`，`InstanceId` 都对 | 位姿传了跟原来一样的值 → SetPose 返回 false → 只收到 2 次 |

**写法要求**（和现有测试保持一致）：

- 三行 AAA：`// Arrange` / `// Act` / `// Assert`，各段之间空行；
- 每句 `Assert` 带消息，说清「期望什么」，例如 `Assert.AreEqual(1, model.Version, "Add 成功应该 +1 版本");`
- 一个用例只测一件事，**不要**在一条里既测 Add 又测 Remove（第 5 条测的是「事件次数」这一个横切点，属于例外）。

### 8.3 可选第 6 条（加分，不计入 55/55）

`ConfigFurnitureDefSource_MapsRows_AndSkipsInvalid`：用 `new ConfigService(new DelegateConfigSource(_ => Encoding.UTF8.GetBytes(csv)))` 喂一段 CSV 字节 → `ConfigData.Init(config)` → `new ConfigFurnitureDefSource()`，断言好行能查到、坏行被跳过（`All.Count == 2`）。

三件事必须做对，否则会互相污染：

1. **`DelegateConfigSource` 收的是 `byte[]`**（二进制时代改的），不是 string → `Encoding.UTF8.GetBytes(...)`；旧测试里的 `Func<string,string>` 构造是兼容口子，新代码别再用。
2. **`ConfigData` 是进程级静态入口** → 测试结束必须 `[TearDown] ConfigData.Clear()`，否则后一个用例会看到前一个塞进去的表（现有 `ConfigPipelineTests` 已经这么做了，照抄）。
3. **坏行会 `Log.E`，而 UTF 默认把「未预期的 Error」判成测试失败** —— 不是「多一条日志」，是**整条用例红**。必须在触发之前声明预期：

   ```csharp
   UnityEngine.TestTools.LogAssert.Expect(
       UnityEngine.LogType.Error,
       new System.Text.RegularExpressions.Regex(@"家具 3 配置非法"));
   ```

   这条是验收时实测踩到的（2026-12-10）：探针第一次跑，`Probe_04` 直接失败在 `Log:E`，报 `Unhandled log message`。**任何会打 `Log.E` 的测试都必须配 `LogAssert.Expect`**。
做了写进 report 的「加分」；不做不影响 2.1。

---

## 9. 跑测试与判读

1. **退出 Unity 编辑器**（工程锁）。
2. 执行第 1 节那条命令。
3. 看 `Docs/media/editmode-results.xml` 第一行：

```
<test-run ... total="55" passed="55" failed="0" ...>
```

| 现象 | 原因 | 处理 |
|---|---|---|
| `total="45"` | `ConfigData` 的 5 条没进来 | 生成物没重新生成 / 没被 add，跑 `Rebuild All` |
| `total="50"` | 你的 `RoomModelTests` 没编译进去（asmdef 没加 `PetParty.Gameplay` / 文件不在 Tests 目录） | 看 Console 编译错误 |
| 编译错 `The type 'FurnitureRow' could not be found` | 适配器放错程序集了 | 检查它在 `GamePlay/` 且 asmdef 引用了 Generated |
| 编译错 `circular dependency` | 把 Generated 加进了 Scripts 的引用 | 撤销，按第 3 节做 |
| 5 条里挂 1 条 | 大概率是事件次数/版本号语义 | 对照 7.2 的表逐行核 |

---

## 10. 交付什么（照这个交，我按 06 的 2.1 判）

### 10.1 代码（6 个新文件 + 1 个改动）

| 文件 | 说明 |
|---|---|
| `Scripts/Placement/Pose2.cs` | 值类型位姿 |
| `Scripts/Placement/FurnitureRecord.cs` | 实例记录 |
| `Scripts/Placement/FurnitureDef.cs` | 定义 + `IFurnitureDefSource` |
| `Scripts/Placement/RoomModel.cs` | 容器 + 版本 + 事件 |
| `GamePlay/ConfigFurnitureDefSource.cs` | 配置适配器（读 `ConfigData.Furnitures`） |
| `GamePlay/PetParty.Gameplay.asmdef` | 新程序集 |
| `Tests/EditMode/RoomModelTests.cs` | 5 条测试 |

### 10.2 Commit（仓库已建好，直接交）

**不用再 `git init`** —— 仓库 2026-12-09 已建，W5 要用的「零改动」基线就是第一个提交 `a0b639a`。今天开工前的工作区是干净的（`git status` 无改动），所以你现在写下的每一行都能干净地归到今天的这个提交里：

```powershell
cd D:\PetParty\PetParty
git add Assets/Scripts/Placement Assets/GamePlay Assets/Tests/EditMode Assets/Config
git commit -m "feat(w2.1): 三层数据建模 + RoomModel（版本/事件）+ 5 条 EditMode 测试"
```

> 三个注意点：
> 1. **`Assets/Config`** 也要 add —— 如果你顺手改动了 CSV 或重跑了 `Rebuild All`，生成物和 `schemaHash` 必须跟表一起进版本库，否则别人拉下来编译不过。
> 2. 新增文件旁边的 `.meta` 已在你 add 的目录里，会一起进去，不要漏（漏了 Unity 每次重新生成 GUID）。
> 3. **`Docs/w2-d1-tutorial.md` 这个文件本身也在版本库里**，改它单独提一个 `docs:` 提交，别混进功能提交。

之后的粒度：一天一个 commit，按知识点拆（`feat(w2.2): 拾取与幽灵`、`feat(w2.3): OBB+SAT 12 用例` …），不要一天一个「update」。

### 10.3 `Docs/w2-report.md`（D1 部分，四段就够）

> **模板已建好，直接填**：[w2-report.md](w2-report.md)。里面把「事实」和「你自己写的 `⬜`」分开了，D2–D5 继续往同一份文件追加小节，不要每周新建。
> 下面是缩略版，只用作对照：

```markdown
# W2 交付
## 做了什么（D1）
- 三层数据：FurnitureDef（静态）/ FurnitureRecord（实例）/ RoomModel（容器+Version+Changed）
- 适配器 ConfigFurnitureDefSource：ConfigData.Furnitures（FurnitureRow）→ FurnitureDef，坏行 Log.E + 跳过
- 5 条 EditMode 测试，全量 55/55

## 三个关键决定（为什么，放弃了什么）
1. Record 用 readonly struct —— 放弃「原地改位姿」的写法，换来字典内行为可预测
2. 适配器单独放 PetParty.Gameplay —— 因为 Generated→Scripts 单向引用，Scripts 不能反向依赖（放弃「一个文件搞定」）
3. SetPose 位姿没变返回 false —— 放弃「一律 +1 版本」，换来撤销栈不被无意义步数污染

## 数据
- 100 件：Count=100，Version=100，耗时 < 1ms（测试内断言）

## 没做的 / 已知问题
- 未做 id 读档恢复（W3 存档）
- Kind 暂存 string（W2.7 检查链需要再升枚举）
```

### 10.4 证据（`Docs/media/`）

> **2026-12-10 起，截图不再是必需项**：`06 §12` 已把 D1 的证据改成机器可复核的文件（XML + 证据汇总 md）。截图只在你想给面试官看时补。

- `w2-d1-tests.png` —— Test Runner 55/55 或 XML 第一行截图（**可选**）；
- `w2-d1-dump.png` —— 一段临时调试输出（或第 1 条测试的 `TestContext.WriteLine`）打印 100 件记录；
- `w2-d1-scene.png` —— SampleScene 层级里**没有任何家具对象**（证明「加家具不改场景」）。

> 临时调试代码别提交（用完删掉），证据只留截图。

### 10.5 验收对照

| 06 里的项 | 通过标准 | 你这天怎么满足 |
|---|---|---|
| **2.1 数据分层** | 三层职责清晰；加家具不改场景 | 四个文件的职责表 + `w2-d1-scene.png` |
| G1 交付齐全 | 代码 + report + 测试 + 证据 | 10.1–10.4 |
| G2 分层 | 框架层不出现业务引用；玩法层不直接调 `LoadAsync` | 适配器读 `ConfigData`（生成物）做映射，Scripts 不引用 Generated |
| G3 测试 | 纯逻辑有 EditMode 测试且全绿 | 5 条，55/55 |
| G4 无噪音 | Console 无新增 Error | 注意测试里 `Log.E` 的坏行用例（可选第 6 条）会把 Error 打出来，其余不能有 |
| G5 数据可复现 | 数字附场景/数量/环境 | report 里写清「100 件 / EditMode / 本机」 |
| G6 报告质量 | 3 个关键决定 + 没做的 | 10.3 模板 |

---

## 11. 自查清单（交之前逐条打勾）

- [ ] `Pose2` 是 `readonly struct`，构造里归一化了角度，`Approximately` 不用 `==`
- [ ] `FurnitureRecord` 里**没有** `Transform`、没有 `Vector3`、没有尺寸
- [ ] `FurnitureDef` 是 class，`RoomModel` 只通过 `IFurnitureDefSource` 查定义
- [ ] `RoomModel.Add` 先校验后写入，失败不脏数据
- [ ] `Version` 只在成功时 +1；`SetPose` 位姿没变返回 false
- [ ] `Changed` 三类事件各发一次，`Removed` 里带被删记录的快照
- [ ] `Records` 对外是 `IReadOnlyDictionary`
- [ ] `AllocateId` 单调递增，且 `Add` 传入更大 id 时会顶上去
- [ ] 5 条测试命名与 8.2 一致，断言都带消息
- [ ] 适配器从 `ConfigData.Furnitures` 取数（不再 `Load<FurnitureRow>`），未就绪时 `Log.E` + 空表
- [ ] 全量 55/55；`Docs/w2-report.md` 四段写完；三张截图放进 `Docs/media/`
- [ ] `Assets/GamePlay/PetParty.Gameplay.asmdef` 存在且引用正确
- [ ] 没有手改 `Config/Generated/*`（生成物只读）

---

## 12. 卡住了怎么分诊

| 症状 | 先看这里 | 大概率原因 |
|---|---|---|
| 编译不过，提示找不到 `FurnitureRow` | 第 3 节 | 适配器在 Scripts 里 / asmdef 没引用 Generated |
| 编译不过，提示循环引用 | 第 3.1 节 | 给 Scripts 加了 Generated 引用 |
| 测试数还是 45 | 生成物 | `ConfigData.cs` 没生成/没编进来，跑一次 `Rebuild All` |
| 测试数还是 50 | asmdef | Tests 程序集没引用 `PetParty.Gameplay`，或文件不在 `Tests/EditMode/` |
| 适配器拿到 0 条 | 6.3 | `ConfigData.IsReady == false`（启动没 `PreloadAsync/Init`）或 CSV 没构建 |
| 第 3 条挂：Version 不是 2 | 7.2 | `SetPose` 里先 `Version++` 再比较位姿 |
| 第 5 条挂：只收到 2 次 | 8.2 第 5 条 | `SetPose` 传了相同位姿，被「幂等」逻辑挡掉 |
| 中文注释乱码 | Unity 导入设置 | 文件存成 UTF-8 无 BOM |

---

## 附录 A：参考实现（**先自己写，卡住 30 分钟再看**）

<details>
<summary>展开看参考代码</summary>

```csharp
// Scripts/Placement/Pose2.cs
using UnityEngine;

namespace PetParty.Placement
{
    /// <summary>房间局部平面上的位姿：只绕 Y 轴、缩放走档位。</summary>
    public readonly struct Pose2
    {
        /// <summary>平面坐标：Pos.x = X 轴，Pos.y = Z 轴（不是竖直方向）。</summary>
        public readonly Vector2 Pos;
        public readonly float RotY;
        public readonly int ScaleIndex;

        public float X => Pos.x;
        public float Z => Pos.y;

        public Pose2(float x, float z, float rotY, int scaleIndex)
            : this(new Vector2(x, z), rotY, scaleIndex) { }

        public Pose2(Vector2 pos, float rotY, int scaleIndex)
        {
            Pos = pos;
            RotY = Mathf.Repeat(rotY, 360f);
            ScaleIndex = scaleIndex;
        }

        public bool Approximately(Pose2 other, float eps = 1e-4f)
        {
            return Mathf.Abs(X - other.X) <= eps
                && Mathf.Abs(Z - other.Z) <= eps
                && Mathf.Abs(Mathf.DeltaAngle(RotY, other.RotY)) <= eps
                && ScaleIndex == other.ScaleIndex;
        }

        public override string ToString()
            => $"(x={X:F2}, z={Z:F2}, rot={RotY:F1}°, scale={ScaleIndex})";
    }
}
```

```csharp
// Scripts/Placement/FurnitureRecord.cs
namespace PetParty.Placement
{
    /// <summary>房间里的一个家具实例。只存能重建世界的最小集，不含 Transform。</summary>
    public readonly struct FurnitureRecord
    {
        public readonly int Id;
        public readonly int DefId;
        public readonly int FormIndex;
        public readonly Pose2 Pose;

        public FurnitureRecord(int id, int defId, int formIndex, Pose2 pose)
        {
            Id = id;
            DefId = defId;
            FormIndex = formIndex;
            Pose = pose;
        }

        public FurnitureRecord WithPose(Pose2 pose) => new FurnitureRecord(Id, DefId, FormIndex, pose);

        public override string ToString()
            => $"#{Id} def={DefId} form={FormIndex} {Pose}";
    }
}
```

```csharp
// Scripts/Placement/FurnitureDef.cs
using System.Collections.Generic;

namespace PetParty.Placement
{
    public enum FurniturePlacement { Floor, Wall }

    /// <summary>家具的静态定义：来自配置表，一个 Def 被多件实例共享。</summary>
    public sealed class FurnitureDef
    {
        public readonly int Id;
        public readonly string Name;
        public readonly float SizeX;
        public readonly float SizeZ;
        public readonly float ScaleMin;
        public readonly float ScaleMax;
        public readonly FurniturePlacement Placement;
        public readonly bool CanRotate;
        public readonly string Kind;

        public FurnitureDef(int id, string name, float sizeX, float sizeZ,
                            float scaleMin, float scaleMax,
                            FurniturePlacement placement, bool canRotate, string kind)
        {
            Id = id;
            Name = name;
            SizeX = sizeX;
            SizeZ = sizeZ;
            ScaleMin = scaleMin;
            ScaleMax = scaleMax;
            Placement = placement;
            CanRotate = canRotate;
            Kind = kind;
        }
    }

    /// <summary>按 defId 查定义。RoomModel 只依赖这个接口，不依赖配置系统。</summary>
    public interface IFurnitureDefSource
    {
        bool TryGet(int defId, out FurnitureDef def);
        IReadOnlyCollection<FurnitureDef> All { get; }
    }
}
```

```csharp
// Scripts/Placement/RoomModel.cs
using System;
using System.Collections.Generic;

namespace PetParty.Placement
{
    public enum RoomChangeKind { Added, Removed, PoseChanged }

    public readonly struct RoomChange
    {
        public readonly RoomChangeKind Kind;
        public readonly int InstanceId;
        public readonly FurnitureRecord Record;

        public RoomChange(RoomChangeKind kind, int instanceId, FurnitureRecord record)
        {
            Kind = kind;
            InstanceId = instanceId;
            Record = record;
        }
    }

    /// <summary>一个房间的全部家具数据。只存数据，不碰场景对象。</summary>
    public sealed class RoomModel
    {
        readonly Dictionary<int, FurnitureRecord> _records = new Dictionary<int, FurnitureRecord>(64);
        int _nextId = 1;

        public RoomModel(IFurnitureDefSource defs)
        {
            Defs = defs ?? throw new ArgumentNullException(nameof(defs));
        }

        public IFurnitureDefSource Defs { get; }
        public int Count => _records.Count;
        public int Version { get; private set; }
        public IReadOnlyDictionary<int, FurnitureRecord> Records => _records;

        public event Action<RoomChange> Changed;

        public int AllocateId() => _nextId++;

        public bool TryGet(int instanceId, out FurnitureRecord record)
            => _records.TryGetValue(instanceId, out record);

        public bool Contains(int instanceId) => _records.ContainsKey(instanceId);

        public void Add(FurnitureRecord record)
        {
            if (record.Id <= 0)
                throw new InvalidOperationException($"[RoomModel] instanceId 必须 > 0，收到 {record.Id}");
            if (_records.ContainsKey(record.Id))
                throw new InvalidOperationException($"[RoomModel] instanceId {record.Id} 已存在");
            if (!Defs.TryGet(record.DefId, out _))
                throw new InvalidOperationException($"[RoomModel] 找不到家具定义 defId={record.DefId}");
            if (float.IsNaN(record.Pose.X) || float.IsNaN(record.Pose.Z) || float.IsNaN(record.Pose.RotY)
                || float.IsInfinity(record.Pose.X) || float.IsInfinity(record.Pose.Z) || float.IsInfinity(record.Pose.RotY))
                throw new InvalidOperationException($"[RoomModel] 位姿数值非法：{record.Pose}");

            _records.Add(record.Id, record);
            if (record.Id >= _nextId) _nextId = record.Id + 1;

            Version++;
            Changed?.Invoke(new RoomChange(RoomChangeKind.Added, record.Id, record));
        }

        public bool Remove(int instanceId)
        {
            if (!_records.TryGetValue(instanceId, out var record)) return false;

            _records.Remove(instanceId);
            Version++;
            Changed?.Invoke(new RoomChange(RoomChangeKind.Removed, instanceId, record));
            return true;
        }

        public bool SetPose(int instanceId, Pose2 pose)
        {
            if (!_records.TryGetValue(instanceId, out var record)) return false;
            if (record.Pose.Approximately(pose)) return false;

            var updated = record.WithPose(pose);
            _records[instanceId] = updated;

            Version++;
            Changed?.Invoke(new RoomChange(RoomChangeKind.PoseChanged, instanceId, updated));
            return true;
        }
    }
}
```

```csharp
// GamePlay/ConfigFurnitureDefSource.cs
using System;
using System.Collections.Generic;
using PetParty.Config.Generated;   // FurnitureRow / ConfigData
using PetParty.Core;               // Log

namespace PetParty.Placement
{
    /// <summary>把 ConfigData 里的 FurnitureRow 映射成 FurnitureDef。坏行 Log.E + 跳过，不抛。</summary>
    public sealed class ConfigFurnitureDefSource : IFurnitureDefSource
    {
        readonly Dictionary<int, FurnitureDef> _defs = new Dictionary<int, FurnitureDef>(32);

        public ConfigFurnitureDefSource()
        {
            // 启动顺序约定：先 ConfigData.PreloadAsync/Init，再 new 这个适配器
            if (!ConfigData.IsReady)
            {
                Log.E("Placement", "配置未就绪（ConfigData.IsReady=false），家具定义为空；检查启动流程是否调了 PreloadAsync");
                return;
            }

            foreach (var row in ConfigData.Furnitures.Values)
            {
                if (TryMap(row, out var def, out string reason))
                {
                    _defs[def.Id] = def;
                    continue;
                }

                Log.E("Placement", $"家具 {row.Id} 配置非法：{reason}，已跳过");
            }

            Log.I("Placement", $"家具定义加载完成：{_defs.Count} 条");
        }

        public bool TryGet(int defId, out FurnitureDef def) => _defs.TryGetValue(defId, out def);

        public IReadOnlyCollection<FurnitureDef> All => _defs.Values;

        static bool TryMap(FurnitureRow row, out FurnitureDef def, out string reason)
        {
            def = null;
            reason = null;

            if (row.Id <= 0) { reason = "id 必须 > 0"; return false; }
            if (row.SizeX <= 0f || row.SizeZ <= 0f) { reason = $"尺寸必须 > 0（{row.SizeX}×{row.SizeZ}）"; return false; }
            if (row.ScaleMin <= 0f || row.ScaleMin > row.ScaleMax)
            {
                reason = $"缩放区间非法（{row.ScaleMin}–{row.ScaleMax}）";
                return false;
            }
            if (!TryParsePlacement(row.Placement, out var placement))
            {
                reason = $"placement 取值 \"{row.Placement}\" 不是 floor/wall";
                return false;
            }

            string name = string.IsNullOrEmpty(row.Name) ? "#" + row.Id : row.Name;
            def = new FurnitureDef(row.Id, name, row.SizeX, row.SizeZ,
                                   row.ScaleMin, row.ScaleMax, placement, row.CanRotate, row.Kind.ToString());
            return true;
        }

        static bool TryParsePlacement(string raw, out FurniturePlacement placement)
        {
            placement = FurniturePlacement.Floor;
            if (string.IsNullOrEmpty(raw)) return false;

            string v = raw.Trim();
            if (v.Equals("floor", StringComparison.OrdinalIgnoreCase)) { placement = FurniturePlacement.Floor; return true; }
            if (v.Equals("wall", StringComparison.OrdinalIgnoreCase)) { placement = FurniturePlacement.Wall; return true; }
            return false;
        }
    }
}
```

</details>

---

## 附录 B：这一天的 4 个面试问题（W2 过关问题的一部分）

1. **为什么位姿用 struct 而不是 class？** → 值语义 + 零堆分配；配合 `readonly` 防止「改了副本」。
2. **为什么 Record 不存 Transform？** → 数据要能存档/同步/测试，Transform 属于表现层且读档时不存在。
3. **同款家具三把，怎么区分？** → `defId` 是类型、`instanceId` 是实例；字典 key 必须用 instanceId。
4. **`Version` 到底解决什么问题？** → 撤销栈回滚判定、增量同步落后判定、视图重建判定；没有它，W3/W7 都要靠「比整份数据」来判断变化。

---

*本文件是 W2-D1 的施工图。卡住时先看第 12 节分诊表，再翻附录 A。*
