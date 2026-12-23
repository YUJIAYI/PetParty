using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PetParty.Placement
{
    /// <summary>把 RoomModel.Changed 同步成场景里的占位 Cube。撤销/重做/读档都靠它。</summary>
    public sealed class FurnitureViewSync : IDisposable
    {
        private RoomModel _room;
        private Transform _furnitureRoot;
        private float _groundY;
        
        private Dictionary<int, GameObject> _view = new Dictionary<int, GameObject>();
        public FurnitureViewSync(RoomModel room, Transform furnitureRoot, float groundY)
        {
            _room = room;
            _furnitureRoot = furnitureRoot;
            _groundY = groundY;
            _room.Changed += RoomModelChanged;

            foreach (var record in _room.Records)
            {
                AddTrans(record.Key, record.Value);
            }
        }

        public int ViewCount => _view.Count;

        public bool TryGetView(int instanceId, out GameObject view)
        {
            return _view.TryGetValue(instanceId, out view);
        }

        public void Dispose()
        {
            _room.Changed -= RoomModelChanged;
            foreach (var _ in _view)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(_.Value);
                }
                else
                {
                    Object.DestroyImmediate(_.Value);
                }
            }
            _view.Clear();
        }

        private void RoomModelChanged(RoomChange roomChange)
        {
            if (roomChange.Kind == RoomChangeKind.Added)
            {
                AddTrans(roomChange.InstanceId, roomChange.Record);
            }
            if (roomChange.Kind == RoomChangeKind.Removed)
            {
                RemovedTrans(roomChange.InstanceId, roomChange.Record);
            }
            if (roomChange.Kind == RoomChangeKind.PoseChanged)
            {
                PoseChanged(roomChange.InstanceId, roomChange.Record);
            }
        }

        private GameObject AddTrans(int instanceId, FurnitureRecord record)
        {
            FurnitureDef currentDef = _room.GetDef(record.DefId);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Furniture_" + instanceId;
            if (Application.isPlaying)
            {
                Object.Destroy(go.GetComponent<Collider>());    
            }
            else
            {
                Object.DestroyImmediate(go.GetComponent<Collider>());  
            }
            go.transform.SetParent(_furnitureRoot, false);
            go.transform.localPosition = new Vector3(record.Pose.X, _groundY + 0.5f, record.Pose.Z);
            go.transform.localRotation = PlacementMath.RotationY(record.Pose.RotY);
            float f = PlacementMath.ScaleFactor(record.Pose.ScaleIndex, currentDef.ScaleMin, currentDef.ScaleMax);
            go.transform.localScale = new Vector3(currentDef.SizeX * f, 1f, currentDef.SizeZ * f);
            _view.Add(instanceId, go);
            return go;
        }

        private void RemovedTrans(int instanceId, FurnitureRecord record)
        {
            GameObject view;
            if (TryGetView(instanceId, out view))
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(view);
                }
                else
                {
                    Object.DestroyImmediate(view);
                }
                
                _view.Remove(instanceId);
            }
        }

        private void PoseChanged(int instanceId, FurnitureRecord record)
        {
            GameObject view;
            if (TryGetView(instanceId, out view))
            {
                FurnitureDef currentDef = _room.GetDef(record.DefId);
                view.transform.localPosition = new Vector3(record.Pose.X, _groundY + 0.5f, record.Pose.Z);
                view.transform.localRotation = PlacementMath.RotationY(record.Pose.RotY);
                float f = PlacementMath.ScaleFactor(record.Pose.ScaleIndex, currentDef.ScaleMin, currentDef.ScaleMax);
                view.transform.localScale = new Vector3(currentDef.SizeX * f, 1f, currentDef.SizeZ * f);
            }
        }
    }
}