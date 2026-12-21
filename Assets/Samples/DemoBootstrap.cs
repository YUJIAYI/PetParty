using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using PetParty.Config;
using PetParty.Config.Generated;
using PetParty.Core;
using PetParty.Diagnostics;
using PetParty.Events;
using PetParty.UI;

namespace PetParty.Samples
{
    /// <summary>
    /// 一个能直接 Play 的演示：
    ///   配置表 → 事件 → 对象池 → UI 栈 → 定时器 → 诊断
    /// 用法：新建空场景，挂上这个脚本，直接 Play。
    ///
    /// 注意：内置字体不含中文字形，所以 UI 文案用英文；日志里的中文在 Console 正常显示。
    /// </summary>
    public sealed class DemoBootstrap : MonoBehaviour
    {
        const string PanelAddress = "DemoPanel";

        [Tooltip("勾上后在编辑器里也强制读 .bytes，用来提前验证打包路径（等价于 ConfigService.ForceBinary）。")]
        [SerializeField] bool _forceBinary = false;

        GameObject _cubePrefab;
        readonly List<GameObject> _cubes = new List<GameObject>(8);
        DemoPanel _panel;
        int _nextInstanceId = 1;

        void Awake()
        {
            // 用委托工厂现搭 UI，不依赖任何预制体/美术资源
            /*var factory = new DelegateUIViewFactory();
            factory.Register(PanelAddress, DemoUIFactory.BuildPanel);

            Game.Init(uiFactory: factory);
            Game.Config.ForceBinary = _forceBinary;*/
        }

        void Start()
        {
            /*EnsureCamera();

            // 1) 配置表：ConfigData 一次预加载全部表并建好字典（参考 RUAlive StaticData）。
            //    之后业务直接 ConfigData.GetFurniture(id)，不用自己 Load<Row> + 建字典。
            //    换 Addressables provider 时，配置表和 prefab 走同一条路径，这里一行都不用改。
            ConfigData.PreloadAsync(Game.Config, OnConfigReady);*/

            /*var probe = FrameProbe.Attach();
            probe.RegisterCounter("res", () => Game.Res.ActiveCount);
            probe.RegisterCounter("ui",  () => Game.UI.OpenCount); */
            
            Application.targetFrameRate = 60;  // 固定60帧
            QualitySettings.vSyncCount = 0;   // 让 targetFrameRate 生效
        }

        /// <summary>配置表就绪后的启动流程。</summary>
        void OnConfigReady(bool preloadOk)
        {
            // 1) 配置表：ConfigData 已经建好所有表的字典，这里只检查结果 + 直接按 id 取。
            if (!preloadOk || !ConfigData.IsReady)
            {
                Log.E("Demo", preloadOk
                    ? $"配置表解析失败（mode={Game.Config.Mode}）：检查表头类型/列数（菜单 PetParty/Config/Validate）"
                    : $"配置表预加载失败（mode={Game.Config.Mode}）：确认 Assets/Config/furniture.csv 存在，" +
                      "且执行过 PetParty/Config/Rebuild All");
                return;
            }

            Log.I("Demo", $"配置表加载完成（mode={Game.Config.Mode}）：{ConfigData.Furnitures.Count} 行");
            foreach (var kv in ConfigData.Furnitures)
                Log.I("Demo", $"  id={kv.Key} name={kv.Value.Name} place={kv.Value.Placement} kind={kv.Value.Kind} rotate={kv.Value.CanRotate}");

            // 2) 事件绑定（owner 传 this，退出时一把清）
            Game.Events.Bind<FurniturePlacedEvent>(OnPlaced, owner: this);
            Game.Events.Bind<FurnitureRemovedEvent>(OnRemoved, owner: this);

            // 3) 对象池
            _cubePrefab = BuildCubePrefab();
            Game.Pool.Preload(_cubePrefab, 4);

            // 4) UI（Popup 层：按 Esc 可关闭）
            Game.UI.Open(PanelAddress, "PetParty Framework Demo", UILayer.Popup, v => _panel = v as DemoPanel);

            // 5) 定时器
            Game.Timers.Schedule(0.6f, PlaceOne, repeat: true);
            Game.Timers.Schedule(3f, () => SelfCheck.Dump("Demo"));
            Game.Timers.Schedule(9f, () => Log.I("Demo", "演示结束，按 Esc 关闭面板，或停止 Play"));
        }

        void OnDestroy()
        {
            // 演示"按 owner 批量解绑"，避免界面销毁后还在收事件
            Game.Events?.UnbindOwner(this);
        }

        void PlaceOne()
        {
            if (_cubes.Count >= 6) return;

            float angle = _cubes.Count * 60f * Mathf.Deg2Rad;
            var pos = new Vector3(Mathf.Cos(angle) * 1.8f, 0.5f, Mathf.Sin(angle) * 1.8f);

            var go = Game.Pool.Spawn(_cubePrefab);
            go.transform.position = pos;
            _cubes.Add(go);

            Game.Events.Dispatch(new FurniturePlacedEvent(1001, _nextInstanceId++, pos));
        }

        void RemoveOne()
        {
            if (_cubes.Count == 0) return;

            var go = _cubes[_cubes.Count - 1];
            _cubes.RemoveAt(_cubes.Count - 1);
            int id = go.GetInstanceID();
            Game.Pool.Despawn(go);
            Game.Events.Dispatch(new FurnitureRemovedEvent(id));
        }

        void OnPlaced(FurniturePlacedEvent e)
        {
            Log.I("Demo", $"placed def={e.DefId} inst={e.InstanceId} pos={e.Position}");
            RefreshPanel();
        }

        void OnRemoved(FurnitureRemovedEvent e) => RefreshPanel();

        void RefreshPanel()
        {
            if (_panel == null) return;
            _panel.SetBody(
                $"Live furniture : {_cubes.Count}\n" +
                $"Pool report    : see Console\n" +
                $"Events         : EventBus OK\n" +
                $"\nPress Esc to close this popup.\n" +
                $"Then check Console for SelfCheck report.");
        }

        static void EnsureCamera()
        {
            if (Camera.main != null) return;

            var go = new GameObject("Main Camera");
            var cam = go.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.position = new Vector3(0f, 4f, -7f);
            cam.transform.rotation = Quaternion.Euler(25f, 0f, 0f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.86f, 0.90f, 0.94f);
            go.AddComponent<AudioListener>();

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lightGo.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        }

        static GameObject BuildCubePrefab()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "DemoCube";
            go.transform.localScale = Vector3.one * 0.6f;

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                // 用 renderer.material 生成实例，避免改到内置共享材质；
                // 同时兼容 Built-in(_Color) 与 URP(_BaseColor)
                var mat = renderer.material;
                var color = new Color(0.98f, 0.78f, 0.55f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            }

            // 这个对象只当"预制体"用，不参与显示
            go.SetActive(false);
            return go;
        }

        sealed class DemoPanel : UIView
        {
            Text _title;
            Text _body;

            public void Bind(Text title, Text body)
            {
                _title = title;
                _body = body;
            }

            public override void OnOpen(object args)
            {
                if (_title != null) _title.text = args as string ?? "PetParty";
            }

            public void SetBody(string text)
            {
                if (_body != null) _body.text = text;
            }
        }

        static class DemoUIFactory
        {
            public static UIView BuildPanel()
            {
                var root = new GameObject("DemoPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(820f, 620f);

                var bg = root.GetComponent<Image>();
                bg.color = new Color(0.99f, 0.96f, 0.90f, 0.97f);

                var title = CreateText(rect, "Title", "PetParty", 52, new Color(0.28f, 0.22f, 0.18f), TextAnchor.UpperCenter);
                title.rectTransform.anchorMin = new Vector2(0f, 1f);
                title.rectTransform.anchorMax = new Vector2(1f, 1f);
                title.rectTransform.pivot = new Vector2(0.5f, 1f);
                title.rectTransform.anchoredPosition = new Vector2(0f, -48f);
                title.rectTransform.sizeDelta = new Vector2(-80f, 90f);

                var body = CreateText(rect, "Body", "", 30, new Color(0.35f, 0.30f, 0.26f), TextAnchor.UpperLeft);
                body.rectTransform.anchorMin = new Vector2(0f, 0f);
                body.rectTransform.anchorMax = new Vector2(1f, 1f);
                body.rectTransform.offsetMin = new Vector2(50f, 50f);
                body.rectTransform.offsetMax = new Vector2(-50f, -150f);

                var panel = root.AddComponent<DemoPanel>();
                panel.Bind(title, body);
                return panel;
            }

            static Text CreateText(Transform parent, string name, string content, int size, Color color, TextAnchor anchor)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                go.transform.SetParent(parent, false);

                var text = go.GetComponent<Text>();
                text.font = GetBuiltinFont();
                text.text = content;
                text.fontSize = size;
                text.color = color;
                text.alignment = anchor;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;

                return text;
            }

            static Font GetBuiltinFont()
            {
                // 2022+ 是 LegacyRuntime.ttf，老版本是 Arial.ttf
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                return font;
            }
        }
    }
}
