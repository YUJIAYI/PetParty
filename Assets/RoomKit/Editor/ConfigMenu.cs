using UnityEditor;
using UnityEngine;
using RoomKit.Config;

namespace RoomKit.EditorTools
{
    /// <summary>配置表菜单入口。日常只需要记住 Rebuild All 一个。</summary>
    public static class ConfigMenu
    {
        [MenuItem("RoomKit/Config/Rebuild All", priority = 0)]
        public static void RebuildAll()
        {
            ConfigExporter.RebuildAll();
        }

        [MenuItem("RoomKit/Config/Validate", priority = 1)]
        public static void Validate()
        {
            ConfigExporter.ValidateAll();
        }

        [MenuItem("RoomKit/Config/Create Table...", priority = 2)]
        public static void CreateTable()
        {
            ConfigCreateTableWindow.Open();
        }

        [MenuItem("RoomKit/Config/Reveal Generated Folder", priority = 20)]
        public static void RevealGenerated()
        {
            string path = TablePaths.ToAbsolute(TablePaths.GeneratedRoot);
            System.IO.Directory.CreateDirectory(path);
            EditorUtility.RevealInFinder(path);
        }
    }
}
