using System;
using UnityEditor;
using UnityEngine;

namespace PetParty.EditorTools
{
    /// <summary>
    /// 命令行入口（CI/批量生成）：
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod PetParty.EditorTools.ConfigCli.RebuildAll
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod PetParty.EditorTools.ConfigCli.Validate
    /// </summary>
    public static class ConfigCli
    {
        public static void RebuildAll()
        {
            try
            {
                ConfigExporter.RebuildAll(throwOnError: true);
                Debug.Log("[ConfigCLI] RebuildAll OK");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        public static void Validate()
        {
            try
            {
                var errors = ConfigExporter.ValidateAll();
                if (errors.Count > 0)
                {
                    Debug.LogError($"[ConfigCLI] Validate 失败：{errors.Count} 个错误");
                    if (Application.isBatchMode) EditorApplication.Exit(1);
                    return;
                }

                Debug.Log("[ConfigCLI] Validate OK");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }
    }
}
