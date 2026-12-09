using UnityEditor;
using UnityEngine;

namespace PetParty.EditorTools
{
    /// <summary>
    /// 配置表校验入口（保留旧菜单名，方便已有习惯/文档引用）。
    /// 实际校验逻辑在 ConfigExporter/ConfigCsvParser：表头类型、id:int、重复主键、enum 成员、空值、列数。
    /// </summary>
    public static class ConfigValidator
    {
        [MenuItem("PetParty/Validate Config Tables")]
        public static void Validate()
        {
            var errors = ConfigExporter.ValidateAll();
            if (errors.Count == 0)
            {
                Debug.Log("[ConfigValidator] 所有配置表通过校验");
            }
            else
            {
                Debug.LogError($"[ConfigValidator] 发现 {errors.Count} 个问题，详见上方日志");
            }
        }
    }
}
