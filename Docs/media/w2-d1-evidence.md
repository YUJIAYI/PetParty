# W2-D1 验收证据（机器生成，非截图）

> 目的：把 06 §2.1 的两条判据（**三层职责清晰** / **加家具不改场景**）变成可复现的文件证据，不依赖手拍截图。
> 判定约定：凡标「可复现命令」的，任何人按命令重跑都应得到同样结果。

## 0. 运行环境与快照

| 项 | 值 |
|---|---|
| Unity | 2022.3.42f1c1（`D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe`），`-batchmode -nographics` |
| 宿主 | Windows，EditMode 测试平台 |
| 运行方式 | **隔离副本**：`D:\PetParty\_acceptance_20261210-1555`（只拷 `Assets`/`ProjectSettings`/`Packages`，不碰在用的工程，也不需要关编辑器） |
| 快照时间 | 2026-12-10 15:55（编辑器仍开着，未受影响） |
| 源码指纹（SHA256 前 12 位） | `Pose2.cs B9924ED03899` / `FurnitureRecord.cs 3E1BAA175CD6` / `FurnitureDef.cs 0732C5BB881C` / `RoomModel.cs 8CDAB24FF158` / `ConfigFurnitureDefSource.cs FE7E1AECC4DF` / `RoomModelTests.cs F3FAFE77277A` |

> 隔离副本里**额外加了一个探针夹具** `AcceptanceProbe`（6 条，只存在于副本，未进仓库），用来验证「数据层能描述整个房间」「适配器映射真实配置」「位姿校验生效」。

---

## 1. 测试结果

### 1.1 你的套件（干净，无探针）

`Docs/media/w2-d1-acceptance-clean.xml`：

```
total="56" passed="56" failed="0" inconclusive="0" skipped="0"
start-time="2026-12-10 07:56:07Z"（= 北京时间 15:56）
```

+ 组成：45（W1）+ 5（`ConfigData` 静态入口）+ 6（`RoomModelTests`，含 1 条非法位姿）

### 1.2 探针套件（你的 56 + 探针 6）

`Docs/media/w2-d1-acceptance-probe.xml`：

```
total="62" passed="62" failed="0" failed="0"
```

| 探针 | 断言了什么 | 结果 |
|---|---|---|
| `Probe_01_Dump100Records` | 100 次 `Add` → `Count=100`、`Version=100`，并能逐件打出「是什么 / 多大 / 在哪 / 朝哪 / 哪一层」 | ✅ |
| `Probe_02_AllocateId_IsContinuous` | `AllocateId` 连续 1..100，无跳号 | ✅ |
| `Probe_03_RealConfig_MapsPlacementAndSize` | 真实 CSV 5 行全部映射；1001→`Floor` 1.0×0.6、**1003→`Wall`**、`Kind="Storage"`；`All` 非 null | ✅ |
| `Probe_04_BadRow_Skipped` | `sizeX=0` 的坏行触发 `Log.E` 并被跳过（`All.Count==2`），好行保留 | ✅ |
| `Probe_05_SetPose_Invalid_Rejected` | `NaN` 位姿返回 false 且 **`Version` 不变** | ✅ |
| `Probe_06_SetPose_RotDecrease_Accepted` | 90°→45°（角度**变小**）返回 true 且 `Version` +1 | ✅ |

### 1.3 100 件 dump（机器输出，摘录）

```
[DUMP] Count=100 Version=100
[DUMP] id=1, defId=1001, formIndex=0x=0, z=0, rotY=0, scale=0  def=wardrobe 1x0.6 Floor
[DUMP] id=2, defId=1002, formIndex=0x=0.5, z=0, rotY=15, scale=1  def=cat-bed 0.8x0.8 Floor
[DUMP] id=3, defId=1003, formIndex=0x=1, z=0, rotY=30, scale=2  def=painting 0.6x0.1 Wall
[DUMP] id=100, defId=1005, formIndex=0x=4.5, z=4.5, rotY=45, scale=0  def=pufferfish-stool 0.5x0.5 Floor
```

**「一个房间可以被数据完整描述」成立**：每一条都能从 `RoomModel` 反查出「类型（def=wardrobe）、占地（1×0.6）、放置层（Floor/Wall）、位置、朝向、缩放档位」，且**场景里没有任何对应物体**（见 §2）。

> 顺带暴露一个**非阻塞**的格式瑕疵：`formIndex=0x=0` —— `FurnitureRecord.ToString()` 里 `formIndex` 和 `Pose` 之间少了个分隔符（`FurnitureRecord.cs:31`）。只影响调试输出可读性，不影响数据。

---

## 2. 「加家具不改场景」的证据

### 2.1 场景里根本没有家具物体

`Assets/Scenes/SampleScene.unity` 静态统计：

| 计数项 | 值 |
|---|---|
| `GameObject:` 节点 | **3** |
| 对象名 | `GameObject` / `Directional Light` / `Main Camera` |
| `MeshRenderer:` | **0** |
| `MeshFilter:` | **0** |
| `Collider:` | **0** |

一个没有任何 `MeshRenderer` 的场景，**不可能有手摆家具**。

### 2.2 场景文件在整个 D1 期间零改动

```
$ git status --short -- Assets/Scenes      →  （空）
$ git log --oneline -1 -- Assets/Scenes/SampleScene.unity
a0b639a chore: 导入 RoomKit M0 基线（W1 完成，W2-D1 进行中）
```

场景最后一次被改动是 **W1 基线提交**。D1 写了 4 个数据类 + 1 个适配器 + 6 条测试，**没有碰过场景一个字节**。

### 2.3 数据层零场景依赖

对 `Assets/Scripts/Placement/*.cs` 搜索 `GameObject|Transform|MonoBehaviour|Renderer|Camera|Physics` → **0 命中**。`Pose2` / `FurnitureRecord` / `FurnitureDef` / `RoomModel` 全是纯 C#（只用到 `Vector2` / `Mathf` 这类数学类型）。

---

## 3. 分层与依赖方向

| 检查 | 结果 |
|---|---|
| 数据类在 `PetParty.Scripts`（`Assets/Scripts/Placement/`） | ✅ |
| 适配器在 `PetParty.Gameplay`（`Assets/GamePlay/`），唯一同时看到 `Scripts` + `Config.Generated` 的地方 | ✅ |
| `PetParty.Scripts.asmdef` 是否引用了 Generated | ❌ 没有（方向正确：Generated → Scripts 单向） |
| 适配器取数走 `ConfigData.Furnitures`（生成物），不自己 `Load<T>` | ✅ |
| `FurnitureRecord` 是否含 `Transform` / 尺寸 / 颜色等派生数据 | ❌ 没有（只有 `Id/DefId/FormIndex/Pose`） |
| `FurnitureDef` 是否被多件实例共享（class 引用） | ✅ 100 件实例共用 5 个 Def（dump 中 def 名可直接反查） |

---

## 4. 结论

| 06 项 | 判定 | 依据 |
|---|---|---|
| **2.1 数据分层** | **☑** | §1.3（数据可完整描述房间）+ §2（场景零改动、零家具物体）+ §3（依赖方向正确） |
| G3 测试 | **☑** | 56/56，`failed="0"` |
| G4 无新增噪音 | **☑** | 干净跑批无失败；两条 `System.Exception: boom` 是 W1 既有用例的故意抛错 |

---

## 5. 怎么复现（不用关编辑器）

```powershell
$src = 'D:\PetParty\PetParty'; $dst = 'D:\PetParty\_shadow'
robocopy "$src\Assets" "$dst\Assets" /MIR /NFL /NDL /NJH /NJS
robocopy "$src\ProjectSettings" "$dst\ProjectSettings" /MIR /NFL /NDL /NJH /NJS
robocopy "$src\Packages" "$dst\Packages" /MIR /NFL /NDL /NJH /NJS
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath $dst -runTests -testPlatform EditMode `
  -testResults "$dst\Logs\r.xml" -logFile "$dst\Logs\r.log"
```

> 跑完检查 `$dst\Temp\UnityLockfile` 是否还在：在就说明批处理卡在退出（UnityConnect 超时），`Stop-Process` 掉即可，结果文件不受影响。
