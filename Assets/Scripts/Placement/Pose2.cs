using System;
using System.Text;
using UnityEngine;

namespace PetParty.Placement
{
    public readonly struct Pose2 //位姿
    {
        public readonly Vector2 Pos; //二维坐标
        public readonly float RotY;
        public readonly int ScaleIndex; //缩放档位

        public float X => Pos.x;
        public float Z => Pos.y;

        public Pose2(Vector2 pos, float rotY, int scaleIndex)
        {
            Pos = pos;
            RotY = Mathf.Repeat(rotY, 360f);
            ScaleIndex = scaleIndex;
        }
        
        public Pose2(float x, float y, float rotY, int scaleIndex)
        {
            Pos = new Vector2(x,y);
            RotY = Mathf.Repeat(rotY, 360f);
            ScaleIndex = scaleIndex;
        }

        // 比较是否在同一个位置
        public bool Approximately(Pose2 other, float eps = 1e-4f)
        {
            if (Math.Abs(X-other.X) > eps)
            {
                return false;
            }
            if (Math.Abs(Z-other.Z) > eps)
            {
                return false;
            }
            if (Math.Abs(Mathf.DeltaAngle(RotY, other.RotY)) > eps)
            {
                return false;
            }
            if (ScaleIndex != other.ScaleIndex)
            {
                return false;
            }
            return true;
        }
        
        public bool IsValidPose()
        {
            if (float.IsNaN(X) || float.IsNaN(Z) || float.IsNaN(RotY) || float.IsInfinity(X) || float.IsInfinity(Z) || float.IsInfinity(RotY))
            {
                return false;
            }
            return true;
        }
        

        public override string ToString()
        {
            StringBuilder transInfo = new StringBuilder();
            transInfo.Append("x=").Append(X).Append(", z=").Append(Z).Append(", rotY=").Append(RotY).Append(", scale=").Append(ScaleIndex);
            return transInfo.ToString();
        }

    }
}