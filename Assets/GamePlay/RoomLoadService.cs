using System;
using PetParty.Core;
using PetParty.Placement;
using UnityEngine;

namespace PetParty.Save
{
    public sealed class RoomLoadService : IDisposable
    {
        public FurnitureViewSync ViewSync { get; private set; }
        private RoomModel _roomModel;
        private Transform _root;
        private float _groundY;

        public RoomLoadService(RoomModel room, Transform furnitureRoot, float groundY)
        {
            _roomModel = room;
            _root = furnitureRoot;
            _groundY = groundY;
            ViewSync = new FurnitureViewSync(room, furnitureRoot, groundY);
        }

        /// <summary>解码 → 卸旧视图 → Clear → 加数据 → 新建视图 → 数量校验。</summary>
        public SaveLoadResult Load(string json)
        {
            SaveLoadResult result = SaveCodec.Decode(json, _roomModel.Defs);
            ViewSync?.Dispose(); ViewSync = null;       // ① 旧视图先卸
            _roomModel.Clear();                              // ② 清数据
            if (!result.UsedFallback)
            {
                foreach (var rec in result.Records)// ③ 建数据
                {
                    try { _roomModel.Add(rec); } catch (Exception e) { Log.W("Save", "数据加入失败"); }
                }
                   
            }
            
            ViewSync = new FurnitureViewSync(_roomModel, _root, _groundY);   // ④ 数据 → 视图
            if (_roomModel.Count != ViewSync.ViewCount) Log.E("Save", $"数量校验失败 records={_roomModel.Count} views={ViewSync.ViewCount}");
            return result;
        }

        public void Dispose()
        {
            if (ViewSync != null)
            {            
                ViewSync.Dispose();
                ViewSync = null;
            }
        }
    }
    

}