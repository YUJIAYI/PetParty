using System.Collections.Generic;
using UnityEngine;

namespace PetParty.Events
{
    // 事件全部用 readonly struct：泛型委托 + 值类型 = 零装箱。
    // 命名规范：过去式（已经发生的事），不要叫 XxxCommand / XxxRequest。

    /// <summary>玩家成功放下一件家具。</summary>
    public readonly struct FurniturePlacedEvent
    {
        public readonly int DefId;
        public readonly int InstanceId;
        public readonly Vector3 Position;

        public FurniturePlacedEvent(int defId, int instanceId, Vector3 position)
        {
            DefId = defId;
            InstanceId = instanceId;
            Position = position;
        }
    }

    /// <summary>家具被移除（或撤销）。</summary>
    public readonly struct FurnitureRemovedEvent
    {
        public readonly int InstanceId;

        public FurnitureRemovedEvent(int instanceId) => InstanceId = instanceId;
    }

    /// <summary>家具形态切换（Lovania 的"变形"）。</summary>
    public readonly struct FurnitureFormChangedEvent
    {
        public readonly int InstanceId;
        public readonly int FormIndex;

        public FurnitureFormChangedEvent(int instanceId, int formIndex)
        {
            InstanceId = instanceId;
            FormIndex = formIndex;
        }
    }

    /// <summary>进入/退出建造模式。</summary>
    public readonly struct BuildModeChangedEvent
    {
        public readonly bool Entered;

        public BuildModeChangedEvent(bool entered) => Entered = entered;
    }
}
