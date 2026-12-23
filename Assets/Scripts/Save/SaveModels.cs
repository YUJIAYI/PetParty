using System;

namespace PetParty.Save
{
    [Serializable] public sealed class SaveVersionProbe { public int version; }

    [Serializable] public sealed class SaveColumnsV1
    {
        public int[] ids;
        public int[] defs;
        public float[] xs;
        public float[] zs;
        public float[] rots;
    }
    [Serializable] public sealed class SaveFileV1
    {
        public int version = 1;
        public SaveColumnsV1 records;
    }

    [Serializable] public sealed class SaveColumnsV2
    {
        public int[] ids;
        public int[] defs;
        public int[] forms;
        public float[] xs;
        public float[] zs;
        public float[] rots;
    }
    [Serializable] public sealed class SaveFileV2
    {
        public int version = 2;
        public SaveColumnsV2 records;
    }

    [Serializable] public sealed class SaveColumnsV3
    {
        public int[] ids;
        public int[] defs;
        public int[] forms;
        public float[] xs;
        public float[] zs;
        public float[] rots;
        public int[] scales;
    }
    [Serializable] public sealed class SaveFileV3
    {
        public int version = 3;
        public SaveColumnsV3 records;
    }
    

}