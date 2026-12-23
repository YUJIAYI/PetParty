using System;
using System.Collections.Generic;
using PetParty.Core;

namespace PetParty.Placement
{
    public enum RoomChangeKind
    {
        Added = 0, 
        Removed, 
        PoseChanged
    }

    public readonly struct RoomChange
    {
        public readonly RoomChangeKind Kind;
        public readonly int InstanceId;
        public readonly FurnitureRecord Record;   // Removed 时为被删记录的快照

        public RoomChange(RoomChangeKind kind, int instanceId, FurnitureRecord record)
        {
            Kind = kind;
            InstanceId = instanceId;
            Record = record;
        }
    }
    
    public sealed class RoomModel
    {

        private Dictionary<int, FurnitureRecord> _records = new Dictionary<int, FurnitureRecord>(10);
        private int _version;
        private IFurnitureDefSource _defs;
        public RoomModel(IFurnitureDefSource defs)
        {
            _defs = defs?? throw new ArgumentNullException(nameof(defs));
        }

        public IFurnitureDefSource Defs => _defs;
        public int Count => _records.Count;
        public int Version => _version;
        public IReadOnlyDictionary<int, FurnitureRecord> Records => _records;

        public event Action<RoomChange> Changed;

        public FurnitureDef GetDef(int defId)
        {
            _defs.TryGet(defId, out var def);
            return def;
        }

        // 单调递增，从 1 开始
        private int _locateId = 1;
        public int AllocateId()
        {
            return _locateId++;
        }

        public bool TryGet(int instanceId, out FurnitureRecord record)
        {
            return _records.TryGetValue(instanceId, out record);
        }

        public bool Contains(int instanceId)
        {
            return _records.ContainsKey(instanceId);
        }

        public void Add(FurnitureRecord record) // 失败抛 InvalidOperationException
        {
            if (record.Id <= 0)
            {
                throw new InvalidOperationException($"[RoomModel]Add record id 必须大于0，record.Id={record.Id}");
            }
            if (Contains(record.Id))
            {
                throw new InvalidOperationException($"[RoomModel]Add record id 已经存在，record.Id={record.Id}");
            }
            if (!Defs.TryGet(record.DefId, out _))
            {
                throw new InvalidOperationException($"[RoomModel]Add record 不存在模板数据，record.DefId={record.DefId}");
            }
            if (!record.Pose.IsValidPose())
            {
                throw new InvalidOperationException($"[RoomModel]Add record 位姿数据异常,{record.Pose.ToString()}");
            }

            
            _records.Add(record.Id, record);
            _version++;

            if (record.Id >= _locateId)
            {
                _locateId = record.Id + 1;
            }
            Changed?.Invoke(new RoomChange(RoomChangeKind.Added, record.Id, record));
        }

        public bool Remove(int instanceId)
        {
            if (!_records.TryGetValue(instanceId, out var record)) return false;

            _records.Remove(instanceId);
            _version++;
            Changed?.Invoke(new RoomChange(RoomChangeKind.Removed, instanceId, record));
            return true;
        }

        public bool SetPose(int instanceId, Pose2 pose)
        {
            if (!_records.TryGetValue(instanceId, out var record))
            {
                Log.W("SetPose", $"instanceId:{instanceId}家具不存在");
                return false;
            }

            if (record.Pose.Approximately(pose))
            {
                //Log.W("SetPose", $"Pose与原先一致:{pose.ToString()}");
                return false;
            }

            if (!pose.IsValidPose())
            {
                Log.W("SetPose", $"Pose不合法:{pose.ToString()}");
                return false;
            }
            var updated = record.WithPose(pose);
            _records[instanceId] = updated;

            _version++;
            Changed?.Invoke(new RoomChange(RoomChangeKind.PoseChanged, instanceId, updated));
            return true;
        }
        
        public void Clear()
        {
            if (_records.Count == 0) return;
            var ids = new List<int>(_records.Keys);   // 先拷贝 key，不能边遍历边删
            foreach (int id in ids) Remove(id);       // Remove 发 Removed，Validator 才会清网格
        }
    }
}