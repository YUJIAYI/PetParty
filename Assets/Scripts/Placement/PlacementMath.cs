using UnityEngine;

namespace PetParty.Placement
{
    /// <summary>放置相关的纯数学：吸附、角度量化、档位换算。不碰场景对象，可在 EditMode 里跑。</summary>
    public static class PlacementMath
    {
        public const int ScaleCount = 3;          // 档位数：0=最小, 1=中, 2=最大
        public const float RotationStepDefault = 15f;

        /// <summary>把局部平面坐标吸附到格心：p' = floor(p/cell)*cell + cell/2。</summary>
        public static Vector2 SnapToCell(Vector2 localXZ, float cellSize)
        {
            float x = Mathf.Floor(localXZ.x/cellSize) * cellSize + cellSize / 2;
            float y = Mathf.Floor(localXZ.y/cellSize) * cellSize + cellSize / 2;
            return new Vector2(x,y);
        }

        /// <summary>把角度量化到 step 的整数倍，并归一化到 [0,360)。</summary>
        public static float QuantizeRotation(float degrees, float step = RotationStepDefault)
        {
            float rotate = Mathf.Round(degrees / step) * step;
            return Mathf.Repeat(rotate, 360);
        }

        /// <summary>档位 → 缩放倍率：0 → min，ScaleCount-1 → max，中间线性。索引超界自动夹紧。</summary>
        public static float ScaleFactor(int scaleIndex, float scaleMin, float scaleMax)
        {
            int index = Mathf.Clamp(scaleIndex, 0, ScaleCount - 1);
            return Mathf.Lerp(scaleMin, scaleMax, index/(float)(ScaleCount-1));
        }

        /// <summary>绕 Y 轴的旋转：视图唯一允许的旋转。</summary>
        public static Quaternion RotationY(float degrees)
        {
            return Quaternion.Euler(0f, degrees, 0f);
        }
    }
}