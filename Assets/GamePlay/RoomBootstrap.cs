using System;
using PetParty.Config.Generated;
using PetParty.Core;
using UnityEngine;

namespace PetParty.Placement
{
    public class RoomBootstrap:MonoBehaviour
    {
        private PlacementPreviewer previewer => gameObject.GetComponent<PlacementPreviewer>();
        private RoomModel _room;
        private void Start()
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
    }
}