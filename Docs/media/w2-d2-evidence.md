# W2-D2 验收证据（机器生成，非截图）

> 目的：把 06 的 **2.2 位姿 / 2.3 幽灵预览 / 2.4 拾取** 变成可复核的行为证据。
> 本轮约定：**边界/健壮性问题不判**（`_scaleIndex` 未夹紧、`Setup` 找不到 def 时的回退、`_camera` 判空等），统一记到「已知非阻塞」。

## 0. 运行环境与快照

| 项 | 值 |
|---|---|
| Unity | 2022.3.42f1c1，`-batchmode -nographics`，EditMode |
| 运行方式 | 隔离副本 `D:\PetParty\_acceptance_d2c`（只拷 `Assets`/`ProjectSettings`/`Packages`，不碰在用工程） |
| 快照时间 | 2026-12-15 22:58 |
| 源码指纹（SHA256 前 12） | `PlacementMath.cs B58AB3E52A41` / `RoomFrame.cs C7D1D5921104` / `GroundPicker.cs 9ACD39BBBB0F` / `GhostView.cs 71B29D1C7FB6` / `PlacementPreviewer.cs 8D0AFB035740` / `RoomBootstrap.cs 61580DC83453` |

> 副本里另加了 9 条验收探针 `D2AcceptanceProbe`（不入库），用来验证「只能靠画面判断」的那部分**可判定逻辑**。

---

## 1. 测试结果

`Docs/media/w2-d2-acceptance.xml`：

```
total="70" passed="70" failed="0" inconclusive="0" skipped="0"
start-time="2026-12-15 14:58:47Z"（= 北京时间 22:58）
```

| 组成 | 条数 | 结果 |
|---|---|---|
| W1 基线 + ConfigData + RoomModel + PlacementMath（你的套件） | 61 | **61/61** |
| 验收探针 `D2AcceptanceProbe` | 9 | **9/9** |

### 9 条探针各自证明了什么

| 探针 | 对应 06 项 | 断言 |
|---|---|---|
| `P01_RotationY_IsUnitQuarterTurn_AndStaysYOnly` | 2.2 | 90° → forward 指向 +X，无竖直分量，单位四元数 |
| `P02_ScaleIndex_MapsToMinMidMax_AndClamps` | 2.2 | 档位 0/1/2 → min/中/max；越界被夹紧（视图倍率） |
| `P03_GhostFollowsRoomRoot_Rotation` | 2.2 | Room 根平移 + 旋转 45° 后，挂在 FurnitureRoot 下的幽灵世界坐标/朝向正确跟随 |
| `P04_Ghost_LayerNoCollider_AndMpbRedGreen` | 2.3 | `Show` 可见；Layer=8；**无 Collider**；MPB `_Color` 绿→红可切换；Hide/Show 正常 |
| `P05_Ghost_MaterialIsShared_NoNewMaterialPerFrame` | 2.3 | 渲染器用的是共享材质实例（`sharedMaterial == M_Ghost`），不是 `new Material` |
| `P06_Pick_RoundTrip_AtMultipleCameraAngles` | 2.4 | 4 个相机角度（40° 斜俯视 / 15° 低角度 / 90° 俯视 / 侧向）下 `WorldToScreenPoint → TryPick` 落点正确 |
| `P07_Pick_ParallelRay_FailsGracefully` | 2.4 | 射线与地面平行返回 false（不产生 NaN/Inf） |
| `P08_Pick_RotatedRoom_RoundTrip` | 2.4 | 房间根旋转 35°、平移后拾取往返正确 |
| `P09_Snap_Deterministic_AndQuantize15` | 2.4 | 同输入吸附结果一致（±0.25 格心）；角度 15° 量化、负角度归一化 345 |

---

## 2. 静态检查

| 检查 | 结果 |
|---|---|
| `Physics.Raycast`（红牌 R1） | 全项目 D2 代码 **0 命中**（拾取是纯数学射线×平面） |
| `new Material` / `renderer.material`（R3） | **0 命中**；幽灵只有 `sharedMaterial` 赋值 + 复用 `MaterialPropertyBlock` |
| 幽灵 Layer | `TagManager.asset` 有 `Ghost` = Layer 8；场景 `PlacementPreviewer._ghostLayer = 8` |
| 幽灵 Collider | `GhostView` 构造时 `DestroyImmediate(Collider)`；探针实测 `GetComponent<Collider>() == null` |
| 幽灵材质 | `Assets/M_Ghost.mat`，Shader = `Sprites/Default`（含 `_Color`，透明天然） |
| 场景结构 | `Room`（挂 `RoomBootstrap` + `PlacementPreviewer`）/ 子节点 `Floor`(scale 5 → 10×10) 与 `FurnitureRoot`；相机/材质引用已赋值 |
| 依赖方向 | `RoomFrame`/`PlacementMath` 在 `Scripts`（不引用生成物）；`GhostView`/`GroundPicker`/`PlacementPreviewer`/`RoomBootstrap` 在 `GamePlay`（适配层） |
| `PlacementPreviewer` 交互流程 | `Update`：Tab 切 Def → Q/E 旋转 15° → 滚轮调档 → `TryPick` → `SnapToCell` → `Contains` → `SetPose`；`TryPick` 失败 `Hide`，恢复后 `if (!Visible) Show`（已修）；**仅 `valid && GetMouseButtonUp(0)` 才 `Commit`** |

---

## 3. 本轮没有机器验证的部分（如实记录）

- **真实鼠标输入链路**（`Input.mousePosition` / `GetMouseButtonUp`）在 batchmode 下无法模拟，只能靠代码走查 + 你在 Play 里的实际操作确认手感（灵不灵、跟不跟随）。
- **2.2 的「房间根移动/旋转后家具跟随」**：探针验证了幽灵跟随 + 静态确认占位家具 `SetParent(_furnitureRoot, false)`，父子链成立；画面级录屏不再要求。
- **边界 / 健壮性**（按约定本轮不判）：`_scaleIndex` 未夹紧、`Setup` 在 `_defId` 不存在时不回退首项、`_camera == null` 直接抛、`RoomFrame` 异常文案、`GhostView` Renderer/材质判空、`using System.Linq` 的首项分配等。

---

## 4. 复现

```powershell
$src = 'D:\PetParty\PetParty'; $dst = 'D:\PetParty\_shadow'
robocopy "$src\Assets" "$dst\Assets" /MIR /NFL /NDL /NJH /NJS
robocopy "$src\ProjectSettings" "$dst\ProjectSettings" /MIR /NFL /NDL /NJH /NJS
robocopy "$src\Packages" "$dst\Packages" /MIR /NFL /NDL /NJH /NJS
& "D:\Unity\Unity 2022.3.42f1c1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath $dst -runTests -testPlatform EditMode `
  -testResults "$dst\Logs\r.xml" -logFile "$dst\Logs\r.log"
```

> 跑完若 `$dst\Temp\UnityLockfile` 仍在，说明批处理卡在退出（UnityConnect 超时），`Stop-Process` 掉该进程即可；结果文件早已写完。
> 探针文件 `__D2AcceptanceProbe.cs` 只在副本里，未进仓库。
