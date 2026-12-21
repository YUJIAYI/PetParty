using System.Text;

namespace PetParty.Placement
{
    public readonly struct FurnitureRecord
    {
        public readonly int Id; //家具唯一标识符
        public readonly int DefId; //配置类型id
        public readonly int FormIndex;//形变类型
        public readonly Pose2 Pose;

        public FurnitureRecord(int id, int defId, int formIndex, Pose2 pose)
        {
            Id = id;
            DefId = defId;
            FormIndex = formIndex;
            Pose = pose;
        }

        public FurnitureRecord WithPose(Pose2 pose)
        {
            return new FurnitureRecord(Id, DefId, FormIndex, pose);
        }



        public override string ToString()
        {
            StringBuilder info = new StringBuilder();
            info.Append("id=").Append(Id).Append(", defId=").Append(DefId).Append(", formIndex=").Append(FormIndex)
                .Append(Pose.ToString());
            return info.ToString();
        }
    }
}