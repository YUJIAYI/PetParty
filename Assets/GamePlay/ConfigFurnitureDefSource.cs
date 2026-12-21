using System.Collections.Generic;
using PetParty.Config.Generated;
using PetParty.Core;

namespace PetParty.Placement
{
    public sealed class ConfigFurnitureDefSource:IFurnitureDefSource
    {
        readonly Dictionary<int, FurnitureDef> _defs = new Dictionary<int, FurnitureDef>(10);

        public ConfigFurnitureDefSource()
        {
            if (!ConfigData.IsReady) { Log.E("ConfigFurnitureDefSource","配置表加载异常,还没准备好或者没初始化"); return; }

            foreach (var furniture in ConfigData.Furnitures.Values)
            {
                string placement = furniture.Placement?.Trim().ToLowerInvariant();
                if (furniture.Id > 0 && furniture.ScaleMin <= furniture.ScaleMax && (placement == "floor" || placement == "wall") && furniture.SizeX > 0 && furniture.SizeZ > 0 && furniture.ScaleMin > 0)
                {
                    FurniturePlacement type = placement switch
                    {
                        "floor" => FurniturePlacement.Floor,
                        "wall" => FurniturePlacement.Wall,
                        _ => FurniturePlacement.Wall
                    };
                    FurnitureDef furnitureDef = new FurnitureDef(furniture.Id, furniture.Name, furniture.SizeX, furniture.SizeZ, furniture.ScaleMin, furniture.ScaleMax, type, furniture.CanRotate, furniture.Kind.ToString());
                    _defs.Add(furniture.Id, furnitureDef);
                }else
                {
                    Log.E("Placement", $"家具 {furniture.Id} 配置非法（size={furniture.SizeX}×{furniture.SizeZ}, scale={furniture.ScaleMin}–{furniture.ScaleMax}, placement=\"{placement}\"），已跳过");
                }
            }
        }
        
        public bool TryGet(int defId, out FurnitureDef def)
        {
            return _defs.TryGetValue(defId, out def);
        }

        public IReadOnlyCollection<FurnitureDef> All => _defs.Values;
    }
}