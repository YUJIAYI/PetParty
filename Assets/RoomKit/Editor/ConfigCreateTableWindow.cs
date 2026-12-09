using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using RoomKit.Config;

namespace RoomKit.EditorTools
{
    /// <summary>
    /// 新建表向导：填表名 + 列名/类型 → 写 CSV（表头即 schema）→ Rebuild All 生成 Row/注册表/二进制。
    ///
    /// 不是必须用这个窗口：任何手工创建/Excel 另存的 CSV，只要表头是 `字段:类型`，
    /// 放入 Assets/RoomKit/Config/ 后点 Rebuild All 效果完全一样。
    /// 窗口存在的意义是让"新建表"从「记住表头语法」变成「填两个输入框」。
    /// </summary>
    public sealed class ConfigCreateTableWindow : EditorWindow
    {
        sealed class ColumnDraft
        {
            public string Name;
            public int TypeIndex;

            public ColumnDraft(string name, int typeIndex)
            {
                Name = name;
                TypeIndex = typeIndex;
            }
        }

        static readonly string[] TypeNames = { "int", "long", "float", "bool", "string", "enum" };

        string _tableName = "new_table";
        readonly List<ColumnDraft> _columns = new List<ColumnDraft>
        {
            new ColumnDraft("id", 0),
            new ColumnDraft("name", 4),
        };

        Vector2 _scroll;

        public static void Open()
        {
            var window = GetWindow<ConfigCreateTableWindow>(true, "新建配置表", true);
            window.minSize = new Vector2(620f, 420f);
            window.Show();
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "表头即 schema：CSV 第一行写成 `id:int,name:string`。\n" +
                "创建后会自动执行 Rebuild All，生成强类型 Row、注册表和 .bytes；" +
                "以后改表只需改 CSV，再点 Rebuild All。",
                MessageType.Info);

            _tableName = EditorGUILayout.TextField("表名（文件/资源 key）", _tableName).Trim();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("列（第一列必须是 id:int）", EditorStyles.boldLabel);

            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MinHeight(220f));
            for (int i = 0; i < _columns.Count; i++)
            {
                var column = _columns[i];
                EditorGUILayout.BeginHorizontal();
                column.Name = EditorGUILayout.TextField(column.Name, GUILayout.Width(220f));
                column.TypeIndex = EditorGUILayout.Popup(column.TypeIndex, TypeNames, GUILayout.Width(100f));

                if (i == 0)
                {
                    GUI.enabled = false;
                    GUILayout.Button("主键", GUILayout.Width(50f));
                    GUI.enabled = true;
                }
                else if (GUILayout.Button("删除", GUILayout.Width(50f)))
                {
                    _columns.RemoveAt(i);
                    i--;
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();

            if (GUILayout.Button("+ 添加列"))
            {
                _columns.Add(new ColumnDraft("column" + _columns.Count, 4));
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("创建 CSV 并生成结构", GUILayout.Height(32f)))
            {
                TryCreate();
            }
        }

        void TryCreate()
        {
            if (!TablePaths.IsValidTableName(_tableName))
            {
                EditorUtility.DisplayDialog("表名非法", "只允许字母、数字、下划线。", "知道了");
                return;
            }

            string csvAssetPath = TablePaths.CsvPath(_tableName);
            string csvFullPath = TablePaths.ToAbsolute(csvAssetPath);
            if (File.Exists(csvFullPath) &&
                !EditorUtility.DisplayDialog("表已存在", $"{csvAssetPath} 已存在，覆盖表头会破坏数据。继续？", "覆盖", "取消"))
            {
                return;
            }

            var names = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            bool hasId = false;
            var header = new StringBuilder();

            for (int i = 0; i < _columns.Count; i++)
            {
                var column = _columns[i];
                string name = column.Name == null ? string.Empty : column.Name.Trim();
                if (name.Length == 0)
                {
                    EditorUtility.DisplayDialog("列名为空", $"第 {i + 1} 列没有名字。", "知道了");
                    return;
                }
                if (!names.Add(name))
                {
                    EditorUtility.DisplayDialog("列名重复", $"列 \"{name}\" 重复。", "知道了");
                    return;
                }

                string type = TypeNames[Mathf.Clamp(column.TypeIndex, 0, TypeNames.Length - 1)];
                if (name.Equals("id", System.StringComparison.OrdinalIgnoreCase))
                {
                    if (type != "int")
                    {
                        EditorUtility.DisplayDialog("id 类型错误", "id 列必须是 int。", "知道了");
                        return;
                    }
                    hasId = true;
                }

                if (i > 0) header.Append(',');
                header.Append(name).Append(':').Append(type);
            }

            if (!hasId)
            {
                EditorUtility.DisplayDialog("缺少 id", "必须有一列 id:int 作为主键。", "知道了");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(csvFullPath));
            File.WriteAllText(csvFullPath, header.ToString() + "\n", new UTF8Encoding(false));
            AssetDatabase.Refresh();

            try
            {
                ConfigExporter.RebuildAll();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("生成失败", e.Message + "\n\n详见 Console。", "知道了");
                return;
            }

            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(csvAssetPath);
            if (asset != null)
            {
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }

            EditorUtility.DisplayDialog(
                "创建完成",
                $"{csvAssetPath}\n已生成 Row / 注册表 / .bytes。\n\n现在可以直接在 CSV 里填数据，改完再点 RoomKit/Config/Rebuild All。",
                "好");
        }
    }
}
