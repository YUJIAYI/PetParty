using System.Collections.Generic;
using PetParty.Placement;

namespace PetParty.Save
{
    public sealed class SaveLoadResult
    {
        public bool UsedFallback;      // true = 回默认（空记录）+ 已经 Log.E
        public int SourceVersion;      // 文件里的 version（失败时为读到的值或 0）
        public int LoadedCount;        // 合法记录数
        public int SkippedCount;       // 被跳过的坏记录数
        public string Message;         // 失败原因/迁移信息
        public List<FurnitureRecord> Records;   // 合法记录（回默认时为空列表）
    }
}