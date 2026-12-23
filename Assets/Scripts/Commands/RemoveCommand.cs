using System;
using PetParty.Placement;

namespace PetParty.Commands
{
// RemoveCommand.cs  —— 构造时就把“被删的那一条”抓住
    public sealed class RemoveCommand : ICommand
    {
        readonly RoomModel _room;
        readonly FurnitureRecord _record;    // Do 之前通过 room.TryGet 取出的单条快照

        public RemoveCommand(RoomModel room, int instanceId) // 找不到 record 抛 InvalidOperationException
        {
            _room = room;
            if (!_room.TryGet(instanceId, out FurnitureRecord record))
            {
                throw new ArgumentException($"RemoveCommand instanceId is not in room{instanceId}");
            }

            _record = record;
        }
        public void Do() => _room.Remove(_record.Id);
        public void Undo() => _room.Add(_record);
    }
}