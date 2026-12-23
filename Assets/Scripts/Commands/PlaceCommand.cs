using PetParty.Placement;

namespace PetParty.Commands
{
    public sealed class PlaceCommand : ICommand
    {
        readonly RoomModel _room;
        readonly FurnitureRecord _record;

        public PlaceCommand(RoomModel room, FurnitureRecord record)   // room/record 判空或交给 Add
        {
            _room = room;
            _record = record;
        } 
        public void Do() => _room.Add(_record);
        public void Undo() => _room.Remove(_record.Id);
    }
}