using PetParty.Placement;

namespace PetParty.Commands
{
    // TransformCommand.cs —— 只存旧/新位姿
    public sealed class TransformCommand : ICommand
    {
        readonly RoomModel _room;
        readonly int _id;
        readonly Pose2 _oldPose;
        readonly Pose2 _newPose;

        public TransformCommand(RoomModel room, int instanceId, Pose2 oldPose, Pose2 newPose)
        {
            _room = room;
            _id = instanceId;
            _oldPose = oldPose;
            _newPose = newPose;
        }
        
        public void Do() => _room.SetPose(_id, _newPose);
        public void Undo() => _room.SetPose(_id, _oldPose);
    }
}