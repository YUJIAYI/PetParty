# 技术轨道：先手写，后接入

> 用途：这份文档是 **00-plan.md 的配套学习卡**。
> 每个技术都按「**原理 → 手写版 → 接入步骤 → 验证 → 面试话术**」五段写，目标是**不懂的人读完能动手**。
>
> 总原则：**先手写一遍，再接官方/中间件，接入必留前后对比。**
> 手写不是为了替代它们，而是为了接入时你知道「它替你做了什么、代价是什么」。
>
> **验收节奏（已修订）**：四张卡的「结构图 + 三道必答题」**不在 W1 验收**，而在**接入当周**——Addressables / Input System 在 W5，URP / xLua 在 W6。W1 只写三行预告（管什么 / 现在替代 / 预期解决什么），接入完再回头对照，标出「猜错的地方」。

---

## 0. 为什么是这个顺序

| 顺序 | 技术 | 什么时候接 | 为什么排这里 |
|---|---|---|---|
| 1 | **Addressables** | W5 | 它是「资源」的地基；越早接，后面 UI/家具/活动都走同一套加载路径 |
| 2 | **Input System** | W5 | 依赖 W4 的 `IInputSource` 抽象；接入只改一层，是「抽象价值」的最佳证明 |
| 3 | **URP** | W6 | 会改材质与合批规则；放在性能数据（W4）之后，才能做「内置 vs URP」对比 |
| 4 | **xLua** | W6 | 独立于渲染/资源；放在最后，因为它只影响「交互逻辑放哪」 |

**为什么不是一开始就接**：四个一起上，你会在「配置没通、材质变粉、输入不响应、Lua 报错」之间来回跳，学不到任何一条链路。**一次只接一个，接完立刻做对比数据**。

---

## 1. Addressables（6–8h）

### 1.1 一句话

把「资源地址」和「资源在哪、怎么打、怎么加载」解耦：你只给地址，它负责查表、加载、引用计数。

### 1.2 原理（先懂这条链）

```
资源文件 ──构建──→ AssetBundle（一堆资源的打包）
                      │
                      ├── catalog（地址 → bundle 的映射表，可远程更新）
                      │
运行时：LoadAssetAsync("Furniture/Chair")
   → 查 catalog 找到 bundle
   → 下载/读取 bundle（本地或远程）
   → 从 bundle 里取出资源
   → 返回 handle（句柄）
Release(handle) → 引用计数 -1 → 0 时卸载 bundle
```

**和 `Resources` 的区别**：

| | Resources | Addressables |
|---|---|---|
| 打包 | 全量进包，无法拆分 | 按 Group 拆 bundle，可按需下载 |
| 路径 | 文件夹路径即名字，改了要改代码 | 地址是逻辑名，可远程改 catalog |
| 卸载 | `UnloadUnusedAssets`（不可控） | 句柄引用计数，精准 |
| 依赖 | 隐式，容易重复 | 构建时分析，可去重 |

**你必须能回答**：
1. catalog 是什么？——地址到 bundle 的映射表，可以随包更新。
2. 引用计数谁维护？——`AsyncOperationHandle`；同一地址加载两次，handle 计数 +1。
3. 为什么会有「重复依赖」？——两个 bundle 都引用了同一张贴图且没共享，各打一份。

### 1.3 手写版在哪

`Scripts/Res/ResLoader.cs` + `IAssetProvider`：

- `LoadAsync(key, onLoaded)` / `Release(key)` / `RefCount` / `Keep`；
- 你现在用的是 `ResourcesAssetProvider`——它把「地址」直接当 Resources 路径。

**这就是为什么当初要抽 `IAssetProvider`**：接入 Addressables 时，`ResLoader` 一行不用改。

### 1.4 接入步骤

1. **装包**：Package Manager → Unity Registry → `Addressables`（2022.3 对应 **1.21.x**）。
2. **建配置**：`Window → Asset Management → Addressables → Groups`，生成 `AddressableAssetsData`。
3. **分组**：按用途建三组——`config`（CSV/配置）、`furniture`（家具 prefab/材质）、`ui`（界面 prefab）。给每个资源勾 `Addressable`，填地址（如 `Furniture/Chair_01`），加 Label。
4. **写 Provider**：

```csharp
public sealed class AddressablesAssetProvider : IAssetProvider {
    public void LoadAsync<T>(string key, Action<T> onLoaded) where T : Object {
        Addressables.LoadAssetAsync<T>(key).Completed += h => {
            if (h.Status == AsyncOperationStatus.Succeeded) onLoaded?.Invoke(h.Result);
            else Log.Error($"Load failed: {key} {h.OperationException}");
        };
    }
    public void Unload(Object asset) => Addressables.Release(asset);
}
```

5. **切 Provider**：`Game.Init(provider: new AddressablesAssetProvider())`——只改启动一行。
6. **远程模拟**：`Addressables Hosting` 起本地服务（默认 8080），把 Profile 的 `Remote.LoadPath` 指过去；构建后验证「首次下载 → 缓存 → 二次秒开」。
7. **分析**：`Analyze` 跑 `Check Duplicate Bundle Dependencies` / `Bundle Layout Preview`，对比「一个 prefab 一个 bundle」vs「按 Label 合并」。

### 1.5 验证清单

- [ ] 切 Provider 后，配置/家具/UI 全部正常加载，`ResLoader` 零改动
- [ ] `Analyze` 无 duplicate 依赖
- [ ] 远程模式：断网有兜底提示，不清空缓存
- [ ] 记录 before/after：bundle 数、总大小、首次加载耗时、内存峰值
- [ ] 能解释「为什么 Use Asset Database 模式下的包体数据是假的」

> ⚠️ 编辑器默认用 `Use Asset Database (fastest)`，它根本不打 bundle。测包体/加载必须切 `Simulate Groups` 或真机 build。

### 1.6 面试 30 秒

> 「资源系统的本质是『地址 → 定位 → 加载 → 引用计数 → 释放』。我先手写了 `ResLoader` 的引用计数和 `IAssetProvider`，再接 Addressables，发现它把这套做成了 catalog + handle：我要管的只剩分组策略和释放时机。接入时 `ResLoader` 一行没改，这验证了抽象边界是对的。」

### 1.7 坑

- 忘记 `Release` 导致 bundle 常驻（用 W1 的泄漏面板抓）；
- 同一资源被两个 Group 引用 → 打两份；
- 编辑器模式下「加载成功」不代表打包后成功（路径/大小写/依赖都可能不同）。

---

## 2. Input System（4–6h）

### 2.1 一句话

把「设备按键」抽象成「动作」，同一套逻辑同时吃键鼠、手柄、触屏。

### 2.2 原理

```
设备 Device（Keyboard / Gamepad / Touchscreen）
   └── 控件 Control（buttonSouth / leftStick / position）
          └── 动作 Action（Confirm / Move / Point）  ← 你的代码只认这一层
                 └── 绑定 Binding（一个动作可绑多个控件）
```

旧 Input 是「`Input.GetKey(KeyCode.E)`」——**设备名写死在代码里**；新系统是「声明 `Confirm` 动作，绑 `E`、`Space`、`Gamepad/buttonSouth`」，代码只订阅动作。

**三个关键概念**：
- **Action Map**：一组动作的集合，可按场景启停（玩法/UI 各一张，避免抢输入）；
- **Control Path**：`<Gamepad>/buttonSouth` 这种路径字符串，决定绑哪个控件；
- **PlayerInput / InputSystemUIInputModule**：帮你把动作分发给多个玩家 / 接进 UGUI。

**你必须能回答**：
1. Action 和 Binding 的关系？——一个动作可绑多个控件，任一触发都回调。
2. 为什么 UI 和玩法要分 Map？——同一按键在两边含义不同，靠 Map 启停切换。
3. 设备热插拔怎么感知？——`InputSystem.onDeviceChange`。

### 2.3 手写版在哪

W4 里写的 `IInputSource`（键鼠/手柄的读取抽象）+ `InputRouter`。

这一步的意义：**没有这层抽象，接入新输入系统就要改遍所有交互代码**。

### 2.4 接入步骤

1. **装包**：Package Manager → `Input System`（1.7.x）。
2. **切换后端**：Project Settings → Player → **Active Input Handling = Both**（保留旧输入兜底，改完会重启编辑器）。
3. **建资产**：右键 → Create → Input Actions，命名 `PetParty.inputactions`。
   - Map `Player`：`Move`(Value/Vector2)、`Confirm`(Button)、`Cancel`(Button)、`Rotate`(Value/float)、`Pickup`(Button)；
   - Map `UI`：`Navigate`、`Submit`、`Cancel`、`Point`、`Click`。
4. **写适配器**：

```csharp
public sealed class InputSystemSource : IInputSource, IDisposable {
    readonly PetPartyControls _c;
    public event Action<InputDeviceKind> DeviceChanged;
    public InputSystemSource() {
        _c = new PetPartyControls();
        _c.Player.Enable();
        InputSystem.onDeviceChange += (d, ch) => {
            if (ch == InputDeviceChange.Added || ch == InputDeviceChange.Removed)
                DeviceChanged?.Invoke(CurrentKind());
        };
    }
    public Vector2 Move => _c.Player.Move.ReadValue<Vector2>();
    public bool Confirm => _c.Player.Confirm.WasPressedThisFrame();
    public void SetMode(bool ui) { /* Player.Disable(); UI.Enable(); 或反之 */ }
    public void Dispose() => _c.Dispose();
}
```

5. **UI 接入**：`EventSystem` 上把 `StandaloneInputModule` 换成 `InputSystemUIInputModule`；手柄焦点仍靠 `Selectable` 自动邻居。
6. **提示图标**：订阅 `DeviceChanged` → 切键鼠/手柄图标。

### 2.5 验证清单

- [ ] 键鼠、手柄都能完成「放置 + 撤销 + 打开背包」
- [ ] 热插拔手柄，提示图标 1 帧内切换
- [ ] 打开 UI 时玩法输入被禁用（无穿透）
- [ ] 同一 Action 绑了 2 个以上控件，都生效
- [ ] 切 Map 时不丢按键状态（避免「按住时切 Map 卡住」）

### 2.6 面试 30 秒

> 「输入的本质是『设备 → 控件 → 动作 → 回调』。旧 Input 把设备名写进业务代码；新系统把设备和动作解耦，所以同一套 UI 逻辑能同时跑键鼠和手柄。我先写了 `IInputSource` 再换实现，业务层一行没改。」

### 2.7 坑

- `Active Input Handling` 改完要重启；Both 模式下两套输入会**同时响应**，必须用 `enabled` 明确二选一；
- `WasPressedThisFrame` 在 `Update` 里读，别在 `FixedUpdate`；
- 手柄 UI 焦点丢失很常见：面板关闭后要显式 `SetSelectedGameObject(上一级)`。

---

## 3. URP（6–8h，可选）

### 3.1 一句话

把「固定管线」换成「可插拔的 Pass 列表」，你能在指定时机插入自己的渲染步骤。

### 3.2 原理

```
内置管线：Camera → 固定的 Forward/Deferred 流程（你改不了顺序）
URP：      Camera → UniversalRenderer → [Pass1, Pass2, Pass3 ...]（可插）
                                        ↑
                         ScriptableRendererFeature 在这里插入
```

**关键概念**：
- **URP Asset**：质量档（阴影距离、MSAA、Render Scale）；
- **Renderer Data**：这个档位用哪些 Pass；
- **Renderer Feature**：插入点，`Create()` 建 Pass、`AddRenderPasses()` 注册；
- **RenderPassEvent**：插入时机（`BeforeRendering` / `AfterRenderingOpaques` / `AfterRenderingTransparents` / `AfterRenderingPostProcessing`）；
- **SRP Batcher**：同 Shader 变体的对象合批，要求材质属性布局一致（CBUFFER）；
- **`MaterialPropertyBlock` 与 SRP Batcher 冲突**：逐实例属性会让该物体退出 SRP Batcher 批次——**这正好会打到 W2.3 的幽灵染色**。

**你必须能回答**：
1. Renderer Feature 和 Pass 的区别？——Feature 是「注册器」，Pass 是「真正干活的」。
2. 描边该插在哪个阶段？——`AfterRenderingOpaques`（不透明画完、透明之前）。
3. 为什么迁移后材质变粉？——Shader 不兼容/未升级。

### 3.3 手写版在哪

W4 的「合批三件套」（静态合并 / Instancing / 动态合批）——URP 下多一条 SRP Batcher，规则变了，但**合批的本质没变**。

### 3.4 接入步骤

1. **装包**：`Universal RP`（14.0.x）。
2. **建资产**：Create → Rendering → URP Asset（含 Renderer），Project Settings → Graphics 指定；Quality 里每档指定对应 Asset。
3. **升级材质**：Edit → Rendering → Materials → **Upgrade Project Materials to URP**（内置 Standard 会转 URP/Lit）。
4. **写描边 Feature**（最小实验）：

```csharp
public sealed class OutlineFeature : ScriptableRendererFeature {
    class Pass : ScriptableRenderPass {
        public override void Execute(ScriptableRenderContext ctx, ref RenderingData data) {
            // 1) 只画 Outline 层；2) 背面扩张；3) CommandBuffer 提交
        }
    }
    Pass _pass;
    public override void Create() => _pass = new Pass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };
    public override void AddRenderPasses(ScriptableRenderer r, ref RenderingData d) => r.EnqueuePass(_pass);
}
```

5. **量化**：Frame Debugger 看 Pass 顺序；对比 SRP Batcher 开/关的 `SetPass Calls`。
6. **对比**：同场景内置 vs URP 的 DrawCall / SetPass / 帧时间。

### 3.5 验证清单

- [ ] URP 下画面正常，无粉色材质
- [ ] 描边 Feature 可开关，只影响 Outline 层
- [ ] SRP Batcher 打开后 SetPass 明显下降（有截图）
- [ ] 给出「内置 vs URP」对比表
- [ ] 能解释「为什么幽灵染色会打断 SRP Batcher，怎么绕」

### 3.6 面试 30 秒

> 「URP 的价值是把渲染管线变成可插拔的 Pass 列表。我写过一个描边 Renderer Feature，知道该插在哪个阶段、为什么要控 Layer 和材质数量。迁移时还踩到 `MaterialPropertyBlock` 与 SRP Batcher 冲突，逼我把幽灵染色改成共享材质 + 顶点色。」

### 3.7 坑

- 材质升级后 Shader 引用丢失（尤其自定义 Shader）；
- URP 下 `Camera.main` 的 Post Processing 开关在 Camera 组件上，不在 Volume；
- 后处理 Volume 需要 `Global Volume` + Profile，别忘了 Camera 勾 `Post Processing`。

---

## 4. xLua（6–8h，可砍）

### 4.1 一句话

把「系统/玩法逻辑」放进 Lua，改脚本不重编包；C# 只保留原子能力。

### 4.2 原理

```
C# ←→ Lua 的桥：生成的 wrap 代码（静态绑定，避免反射）
   LuaEnv（一个 Lua 虚拟机）
     ├── AddLoader：告诉它 require "xxx" 去哪读
     ├── DoString / DoFile：执行脚本
     └── LuaTable：C# 侧的 Lua 表引用（要 Dispose）
```

**为什么快**：xLua 在编译期生成 `XXXWrap.cs`，把「C# 方法调用」变成直接函数调用；没生成绑定的类型走反射（慢 10 倍以上）。

**热更的两种用法**：
- **纯 Lua 逻辑层**：系统逻辑写在 Lua，C# 只提供 API —— 改逻辑不用发版；
- **hotfix**：给已有 C# 方法打补丁（IL 注入），适合修 bug，不适合加新功能。

**你必须能回答**：
1. 为什么要在 Lua 里少做每帧计算？——解释执行 + 跨语言封送，比 C# 慢一个量级。
2. `LuaTable` 为什么要 Dispose？——它持有 Lua 侧引用，不释放会阻止 Lua GC。
3. hotfix 和「纯 Lua 逻辑」的区别？——前者改已有方法体，后者把整块逻辑搬走。

### 4.3 手写版在哪

W5 预留的 `ILogicModule` 接口——「逻辑从哪来」的抽象。

### 4.4 接入步骤

1. **拿 xLua**：GitHub `Tencent/xLua`，把 `Assets/XLua`、`Assets/Plugins` 拷进工程（注意 2022 的 asmdef 与平台 dll）。
2. **常驻 LuaEnv**：

```csharp
_lua = new LuaEnv();
_lua.AddLoader((ref string path) => {
    var p = Path.Combine(Application.streamingAssetsPath, "Lua", path + ".lua");
    return File.Exists(p) ? File.ReadAllBytes(p) : null;
});
_lua.DoString("require('main')");
```

3. **暴露 API**：`[LuaCallCSharp] public static class GameApi { PlaySfx / Toast / SetFurnitureState }`。
4. **把交互流程搬到 Lua**：`Furniture:Interact()` 里调 `GameApi`，C# 侧只留「找到家具 → 调 Lua」。
5. **生成代码**：`XLua → Generate Code`（每次改 `[LuaCallCSharp]` 都要重生成）。
6. **测开销**：1 万次 C#→Lua vs 纯 C#；Lua GC 峰值；`LuaTable` 泄漏检查。

### 4.5 验证清单

- [ ] 改 `.lua` 不重编包生效（录屏）
- [ ] 跨语言调用开销有数据（1 万次耗时）
- [ ] `LuaTable` 全部 Dispose，泄漏为 0
- [ ] Lua 抛异常不崩主线程（pcall + 日志）
- [ ] 能画清「C# 原子能力 / Lua 流程」的边界

### 4.6 面试 30 秒

> 「热更的本质是逻辑与框架分层，Lua 只是载体。C# 提供原子能力，Lua 组织流程；边界越窄，跨语言开销越小。我用 xLua 把家具交互搬到 Lua，改脚本不重编包，同时测了调用开销和 `LuaTable` 泄漏。」

### 4.7 坑

- 忘记 `Generate Code` → 运行时找不到方法；
- `LuaEnv` 全局单例，`Dispose` 顺序不对会崩；
- 平台 dll（`xlua.dll`）要按 x64 放对目录；
- Android 上 `StreamingAssets` 不能直接 `File.ReadAllBytes`（要 `UnityWebRequest`）——**这是热更最常见的线上事故**。

---

## 5. 接入对比模板（每次接入都填）

| 指标 | 接入前（手写） | 接入后（官方） | 结论 |
|---|---|---|---|
| 代码行数 / 改动面 | | | |
| 包体 / bundle 数 | | | |
| 首次加载耗时 | | | |
| 内存峰值 | | | |
| DrawCall / SetPass | | | |
| 帧时间（CPU/GPU） | | | |
| 新增约束 | — | | |

> 这张表就是面试时「你为什么要用它」的答案：**不是因为它流行，是因为这几项数据变了，代价是这几条约束。**

---

## 6. 时间与优先级

| 技术 | 时间 | 优先级 | 不做会怎样 |
|---|---|---|---|
| Addressables | 6–8h | **必做** | 讲不清资源系统，系统岗扣分 |
| Input System | 4–6h | **必做** | 手柄/多设备场景讲不深 |
| URP | 6–8h | 选做 | 不影响系统岗，但少一个「能和 TA 对话」的证明 |
| xLua | 6–8h | 选做（投 Lovania 必做） | 热更/分层讲不实 |

**最小接入组合**（时间紧）：Addressables + Input System（10–14h），URP/xLua 只做「原理卡片 + 30 分钟验证」。
