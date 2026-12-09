# W1 报告 · 原理 + 观测底座

> 日期：2026-12-08
> 状态：**W1 通过**——1.1 20/25、1.2 阶段一已交、1.3 归因完成、1.4 护栏已写
> 一句话：观测底座跑通了；五问的 Q5 用「配置管线交付」替代卷面，四个条件全部达成，EditMode 45/45 全绿。

---

## 1. 五问结论（19/25，修 C 后 20/25）

| 题 | 分数 | 说明 |
|---|---|---|
| Q1 EventBus 快照 | 4 | 机制对，反例具体 |
| Q2 ResLoader 引用计数 | 4 | 四个理由齐，代价偏薄 |
| Q3 UIManager 分层 | 4 | 补了「重建 vs DrawCall」后到位 |
| Q4 DI 组合根 | 4 | 补了「编译过、线上炸」的例子 |
| Q5 配置表 | 4（替代） | 见下 |

**Q5 替代验收（配置管线，四条件）**

| 条件 | 状态 | 证据 |
|---|---|---|
| A 新增表零手写 Row | ✅ | `FurnitureRow.cs` 自动生成，`RKC1` + schemaHash 一致 |
| B 双模式逐字段一致 | ✅ | `G2_TextAndBinary_AreFieldEqual` 通过 |
| C 坏表能干净拦截 | ✅ | `HeaderSchema_RequiresIntId` 通过（守卫改为「缺 id 或类型不是 int 就跳过行解析」） |
| D 文档写了「代价」 | ✅ | `07-config-pipeline.md` §代价 |

**C 的修复**：`ConfigCsvSchema.cs:216` 的守卫改为 `IdIndex < 0 || Type != Int` 时跳过行解析（表头阶段已报错），消除了 `(int)` 强转 string 的 `InvalidCastException`。

**测试现状**：45 个用例，**45 通过 / 0 失败**（`editmode-results.xml`，2026-12-08 20:30 复跑，0.17s）。

> 更正：我此前说「Q5 记 4 分 → 22/25」算错了，18 里已含 Q5 的 2 分，正确是 **18 − 2 + 4 = 20**。修 C 后正好 20/25 过线。

---

## 2. GC 归因（本周最有价值的一段）

**现象**：probe 在编辑器里报 25–47 KB/帧，`max` 出现过 3.4 MB，但业务逻辑已全部屏蔽。

**归因（三层）**

1. **均值被稀疏尖峰带偏**：一次 3.4 MB 尖峰摊到 600 帧就是 5.7 KB/帧，均值不适合这种分布。
2. **口径不同**：`GC.GetTotalMemory` 是**全进程堆大小变化**（含编辑器、后台线程），Profiler 只统计**选中线程**。
3. **展开节点后定位**：`PlayerLoop → GL.Repaint = 368 B`，其余节点 0 B。`GL.Repaint` 是编辑器重绘 Game 视图，Build 里不存在。

**结论**：编辑器里的绝对值不可用于优化判断；业务侧实测 **0 B/帧**（368 B 全在编辑器节点）。精确验收以 Build + Profiler 为准。

**护栏（1.4）**：`GC.GetTotalMemory(false)` 的差值是**上界近似**——包含已分配未回收的垃圾，且 GC 回收那一帧会变负；**精确值必须看 Development Build + Profiler 的 `GC.Alloc` 列**。

**额外发现**：`GC.GetAllocatedBytesForCurrentThread()` 在 Unity 2022 Mono 下恒返回 0——用「每帧 1 MB 已知分配」自检证伪。已回退为堆差值口径。

---

## 3. FrameProbe

**已实现**：FPS（unscaled + EMA）、heapΔ、计数器（`res` / `ui`）、F1 隐藏面板并记录 600 帧环形缓冲、恢复时汇总 avg/max/gc。

**已知缺陷**

- `GetAllocatedBytesForCurrentThread` 是桩，只能用堆差值（口径已在 §2 说明）；
- 统计只有均值，缺 **median / P95**，均值会被尖峰带偏；
- `gc` 计数用 `delta < 0` 判断，会数进堆回缩噪声（应加 `-256KB` 阈值）。

**定位**：W4 千件性能时再换 `ProfilerRecorder("GC Allocated In Frame")`，届时用 Valid + 1MB 自检验证。

> 各字段的含义、公式与相互关系见 [08-frameprobe-metrics.md](./08-frameprobe-metrics.md)。

---

## 4. 配置管线（计划外收获）

- 表头即 schema（`name:type`），生成强类型 Row + 注册表 + schemaHash；
- 编辑器直读 CSV、包内读 `ConfigBin/*.bytes`（`RKC1` 魔数 + hash + 行数），`ForceBinary` 可提前验证打包路径；
- `ConfigBuildHook` 在打包前重导二进制，类型错/主键重复直接中断构建；
- 新增一张表 = 写 CSV + `PetParty/Config/Rebuild All`，零手写 Row。

---

## 5. 技术卡（阶段一完成；阶段二已提前写 Q1.1–Q1.3）

四张卡阶段一（管什么 / 现在替代 / 预期）已交。

提前写的 Q1.1/Q1.2 已按评审意见修正：

| 题 | 修正后 | 状态 |
|---|---|---|
| Q1.1 catalog | 「地址映射到 bundle 的清单，属于版本清单」 | ✅ |
| Q1.2 引用计数 | 「句柄维护（也可自管），同一地址加载两次计数 +1」 | ✅ |

遗留：URP 阶段一写「管什么 = 渲染合批」仍偏窄（核心是**可插拔 Pass 管线**），W6 修正，不阻塞 W1。

---

## 6. 没做 / 风险

- ❌ **C 条件未修**：`id:string` 仍会抛 `InvalidCastException`，Q5 卡在 3 分；
- ⚠️ 探针绝对值不可用（堆差值口径），只能做趋势；
- ⚠️ 技术卡阶段二有两处概念错误，W5 重答；
- ⚠️ Profiler 截图还没归档到 `Docs/media/`。

---

## 7. 证据清单

| 文件 | 内容 |
|---|---|
| `Docs/w1-five-whys.md` | 五问答卷（Q5 追问 2 仍空，因已改实现方案） |
| `Docs/w1-tech-cards.md` | 四张卡阶段一 + 部分阶段二 |
| `Docs/media/editmode-results.xml` | 45 用例 / 44 通过 / 1 失败 |
| `Docs/media/screen-gc.png`、`screen-gc2.png` | probe 隐藏 600 帧汇总 |
| Profiler 截图 | `EditorLoop 0 B`、`PlayerLoop 368 B → GL.Repaint`（待归档） |
