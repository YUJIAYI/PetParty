using System.Collections.Generic;

namespace PetParty.Placement
{
    
    public interface IFurnitureDefSource
    {
        bool TryGet(int defId, out FurnitureDef def);
        IReadOnlyCollection<FurnitureDef> All { get; }
    }

    public enum FurniturePlacement
    {
        Floor = 0, 
        Wall
    }
    public sealed class FurnitureDef
    {
        public int Id;
        public string Name;
        public float SizeX;          // 占地宽（X 方向）
        public float SizeZ;          // 占地深（Z 方向）
        public float ScaleMin;       // 缩放下限
        public float ScaleMax;       // 缩放上限
        public FurniturePlacement Placement;  //放置枚举
        public bool CanRotate;       // 是否可旋转
        public string Kind;          // 暂存字符串；等 W2.7 检查链需要时再升枚举

        public FurnitureDef(int id, string name, float sizeX, float sizeZ, float scaleMin, float scaleMax, FurniturePlacement placement, bool canRotate, string kind)
        {
            Id = id;
            Name = name;
            SizeX = sizeX;
            SizeZ = sizeZ;
            ScaleMin = scaleMin;
            ScaleMax = scaleMax;
            Placement = placement;
            CanRotate = canRotate;
            Kind = kind;
        }
    }
}