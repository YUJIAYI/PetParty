using UnityEditor;
using UnityEngine;
using PetParty.Config;

namespace PetParty.EditorTools
{
    /// <summary>配置表菜单入口。日常只需要记住 Rebuild All 一个。</summary>
    public static class ConfigMenu
    {
        [MenuItem("PetParty/Config/Rebuild All", priority = 0)]
        public static void RebuildAll()
        {
            ConfigExporter.RebuildAll();
        }

        [MenuItem("PetParty/Config/Validate", priority = 1)]
        public static void Validate()
        {
            ConfigExporter.ValidateAll();
        }

        [MenuItem("PetParty/Config/Create Table...", priority = 2)]
        public static void CreateTable()
        {
            ConfigCreateTableWindow.Open();
        }

        [MenuItem("PetParty/Config/Reveal Generated Folder", priority = 20)]
        public static void RevealGenerated()
        {
            string path = TablePaths.ToAbsolute(TablePaths.GeneratedRoot);
            System.IO.Directory.CreateDirectory(path);
            EditorUtility.RevealInFinder(path);
        }
    }
}
