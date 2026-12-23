using System;
using System.Collections.Generic;
using System.Linq;
using PetParty.Core;
using PetParty.Placement;
using UnityEngine;

namespace PetParty.Save
{
    public static class SaveCodec
    {
        public const int CurrentVersion = 3;


        /// <summary>按 Id 升序导出当前房间的 v3 JSON（紧凑字符串）。</summary>
        public static string Encode(RoomModel room)
        {
            var records = room.Records.Values.OrderBy(r => r.Id).ToList(); //按 Id 升序排成 list
            int n = records.Count;
            SaveFileV3 v3 = new SaveFileV3
            {
                version = 3, records = new SaveColumnsV3
                {
                    ids = new int[n], defs = new int[n], forms = new int[n],
                    xs = new float[n], zs = new float[n], rots = new float[n], scales = new int[n]
                }
            };
            for (int i = 0; i < n; i++)
            {
                FurnitureRecord r = records[i];
                v3.records.ids[i] = r.Id; 
                v3.records.defs[i] = r.DefId;
                v3.records.forms[i] = r.FormIndex;
                v3.records.xs[i] = r.Pose.X; 
                v3.records.zs[i] = r.Pose.Z; 
                v3.records.rots[i] = r.Pose.RotY;
                v3.records.scales[i] = r.Pose.ScaleIndex;
            }

            return JsonUtility.ToJson(v3); // 紧凑，不换行
        }

        /// <summary>解析+迁移+逐条校验；不修改 RoomModel、不建视图。</summary>
        public static SaveLoadResult Decode(string json, IFurnitureDefSource defs)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return Fallback(0,"空文件");
            }

            if (defs == null)
            {
                throw new ArgumentException("Decode defs == null");
            }

            SaveVersionProbe probe;
            try
            {
                probe = JsonUtility.FromJson<SaveVersionProbe>(json);
            }
            catch (Exception e)
            {
                return Fallback(0,"JSON 解析失败");
            }

            if (probe == null)
            {
                return Fallback(0,"probe为空");
            }
            int version = probe.version;
            if (version < 1 || version > CurrentVersion)
            {
                return Fallback(version,$"不支持的版本 {version}");
            }

            SaveFileV3 v3;
            try
            {
                v3 = version == 1
                    ? SaveMigrations.V2ToV3(SaveMigrations.V1ToV2(JsonUtility.FromJson<SaveFileV1>(json)))
                    : version == 2
                        ? SaveMigrations.V2ToV3(JsonUtility.FromJson<SaveFileV2>(json))
                        : version == 3
                            ? JsonUtility.FromJson<SaveFileV3>(json) : new SaveFileV3();
            }
            catch (Exception e)
            {
                return Fallback(version,"迁移/解析异常: " + e.Message);
            }


            var cols = v3.records;
            if (cols == null)
            {
                return Fallback(version, "records 缺失");
            }
            int n = cols.ids?.Length ?? -1;
            if (n < 0 )
            {
                return Fallback(version,"长度为0");
                
            }

            if (cols.defs == null || cols.defs.Length != n || cols.forms == null || cols.forms.Length != n 
                                  || cols.rots == null || cols.rots.Length != n || cols.scales == null || cols.scales.Length != n 
                                  || cols.xs == null || cols.xs.Length != n || cols.zs == null || cols.zs.Length != n)
            {
                return Fallback(version,"列长度不一致");
            }


            SaveLoadResult result = new SaveLoadResult();
            result.SourceVersion = version;
            result.Records = new List<FurnitureRecord>();
            result.SkippedCount = 0;
            
            var seen = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                int id = cols.ids[i];
                if (id <= 0 || !seen.Add(id))
                {
                    Log.W("Decode", "重复数据");
                    result.SkippedCount++;
                    continue;
                }

                // 判断家具id是否存在
                if (!defs.TryGet(cols.defs[i], out _))
                {
                    Log.W("Decode", "不存在家具数据");
                    result.SkippedCount++;
                    continue;
                }

                Pose2 pose = new Pose2(cols.xs[i], cols.zs[i], cols.rots[i], cols.scales[i]);
                if (!pose.IsValidPose())
                {
                    Log.W("Decode", "位姿数据不合法");
                    result.SkippedCount++;
                    continue;
                }

                if (cols.forms[i] < 0)
                {
                    Log.W("Decode", "摆放位置数据不合法");
                    result.SkippedCount++;
                    continue;
                }

                if (cols.scales[i] < 0 || cols.scales[i] >= PlacementMath.ScaleCount)
                {
                    Log.W("Decode", "家具缩放数据不合法");
                    result.SkippedCount++;
                    continue;
                }
                
                // 防御：RoomModel.Add 还会做同样校验；这里先挡住，不让它抛
                result.Records.Add(new FurnitureRecord(id, cols.defs[i], cols.forms[i], pose));
                result.LoadedCount = result.Records.Count;
            }
            
            if (result.SkippedCount > 0)
            {
                Log.W("Save", $"跳过 {result.SkippedCount} 条坏记录，读取 {result.LoadedCount} 条");
            }

            result.Message = $"跳过 {result.SkippedCount} 条坏记录，读取 {result.LoadedCount} 条";
            return result;
        }

        private static SaveLoadResult Fallback(int sourceVersion, string msg)
        {
            Log.E("Save", msg);
            return new SaveLoadResult
            {
                UsedFallback = true, SourceVersion = sourceVersion,
                LoadedCount = 0, SkippedCount = 0, Message = msg,
                Records = new List<FurnitureRecord>(),
            };
        }
    }
}