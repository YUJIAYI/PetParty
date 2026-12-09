# RoomKit · Pepey

一个「可交互装修房间」的 Unity 切片，作为求职作品集。底座是自研小框架 **RoomKit**（M0 已落地：`Game` / `EventBus` / `ResLoader` / `PoolManager` / `UIManager` / `Timer` / `Config`），再按 8 周计划逐步长出放置、撤销/存档、交互、性能与官方方案接入。

> 设计取向：**先手写原理，再逐个接入官方方案**，每次接入都要能证明业务层零改动。所以前 4 周没有任何 Addressables / Input System / URP / xLua 依赖，后 4 周才一个个换上去。

## 当前状态

| 阶段 | 内容 | 状态 |
|---|---|---|
| W1 | 观测底座 + 五问 + 配置管线（CSV → 校验 → 生成 C# / 二进制） | ✅ 通过，EditMode **45/45** 全绿 |
| W2 | 家具放置核心（数据层 D1 进行中） | 🚧 进行中 |
| W3–W8 | 命令/存档/交互 → 性能/UI/手柄 → Addressables+Input System → URP+xLua → 变形/同步 → 系统 UI/活动 | 未开始 |

## 环境

- Unity **2022.3.42f1c1**，内置渲染管线（URP 计划在 W6 接入）
- 依赖：`com.gustavopsantos.reflex` 14.4.0（OpenUPM 源，见 `Packages/manifest.json`）、TextMeshPro、uGUI
- 用 Unity Hub 添加本仓库根目录即可（`Assets/` 就在这一层）

## 目录

```
Assets/
  RoomKit/
    Runtime/         RoomKit 运行时：Game/EventBus/ResLoader/Pool/UIManager/Timer/Config/Diagnostics
    Config/          唯一手写的配置源 furniture.csv + 生成的 C# 与 .bytes
    Editor/          配置管线：CSV 校验 → 生成代码 → 生成二进制 → 构建钩子
    Samples/         DemoBootstrap（组装 + 自检）
    Tests/EditMode/  45 条 EditMode 测试
  Scenes/            SampleScene
Docs/                计划、技术卡、验收表、周报、证据
```

程序集依赖方向是硬约束：`RoomKit.Runtime`（不引用生成物）← `RoomKit.Config.Generated`（生成的 `FurnitureRow`）← `RoomKit.Tests.EditMode`；`RoomKit.Editor` 只在编辑器侧。

## 配置管线

`Assets/RoomKit/Config/furniture.csv` 是唯一手写源。改了表之后在编辑器菜单执行 **RoomKit → Config → Rebuild All**，它会校验表、重新生成 `FurnitureRow.cs` 和 `furniture.bytes`；运行时只读生成的二进制，不碰 CSV。

- **RoomKit → Config → Validate**：只校验不生成
- **RoomKit → Config → Create Table...**：新建一张表
- **RoomKit → Config → Reveal Generated Folder**：跳到生成目录

## 验证

1. 打开工程，`Window → General → Test Runner → EditMode → Run All`（45 条应全绿）
2. 打开 `Assets/Scenes/SampleScene.unity` 进 Play，`DemoBootstrap` 会装配容器并跑自检，`FrameProbe` 在 Console 打每月帧的 GC 归属
3. 命令行跑测试（**不要加 `-quit`**，且先退出编辑器）：

```powershell
Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Docs/media/editmode-results.xml
```

## 文档

| 文档 | 内容 |
|---|---|
| [Docs/00-plan.md](Docs/00-plan.md) | 8 周实施计划 |
| [Docs/05-tech-track.md](Docs/05-tech-track.md) | 四张技术卡：原理 → 手写版 → 接入 → 验证 |
| [Docs/06-acceptance.md](Docs/06-acceptance.md) | 验收表（唯一验收基线） |
| [Docs/07-config-pipeline.md](Docs/07-config-pipeline.md) | 配置管线设计 |
| [Docs/08-frameprobe-metrics.md](Docs/08-frameprobe-metrics.md) | FrameProbe 口径与数据 |
| [Docs/w1-report.md](Docs/w1-report.md) | W1 周报 |
| [Docs/09-学习计划与进度.md](Docs/09-学习计划与进度.md) | 进度日志与学习方案全文 |

## 设计红线

- 不用 `Physics.Raycast` 拾取家具（家具可能没有 Collider），用数学平面求交
- 撤销不做整房间快照，只存命令
- 每帧不 `new Material`、不拼字符串
- UI 不塞进一个 Canvas
- 存档不存派生数据
- 运行时业务加载不用 `Resources.Load`
