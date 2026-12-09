using UnityEngine;

namespace PetParty.Core
{
    /// <summary>
    /// 销毁 Unity 对象的统一入口。
    /// 运行时必须用 Object.Destroy（延迟到帧末，在回调里销毁自身也安全）；
    /// 编辑器 / EditMode 下 Object.Destroy 会报错，必须换 DestroyImmediate。
    /// 只做这一件事，统一封装后业务代码不用到处判断 Application.isPlaying。
    /// </summary>
    public static class UnityObjectUtil
    {
        public static void Destroy(UnityEngine.Object obj)
        {
            if (obj == null) return;

            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
