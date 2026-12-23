namespace PetParty.Save
{
    public static class SaveMigrations
    {
        public static SaveFileV2 V1ToV2(SaveFileV1 v1) // 补 forms = 0
        {
            SaveFileV2 v2 = new SaveFileV2();
            v2.version = 2;
            v2.records = new SaveColumnsV2();
            v2.records.defs = v1.records.defs;
            v2.records.ids = v1.records.ids;
            v2.records.rots = v1.records.rots;
            v2.records.xs = v1.records.xs;
            v2.records.zs = v1.records.zs;
            v2.records.forms = new int[v1.records.ids.Length];
            for (int i = 0; i < v1.records.defs.Length; i++)
            {
                v2.records.forms[i] = 0;
            }
            return v2;
        }

        public static SaveFileV3 V2ToV3(SaveFileV2 v2) // 补 scales = 0
        {
            SaveFileV3 v3 = new SaveFileV3();
            v3.version = 3;
            v3.records = new SaveColumnsV3();
            v3.records.defs = v2.records.defs;
            v3.records.ids = v2.records.ids;
            v3.records.rots = v2.records.rots;
            v3.records.xs = v2.records.xs;
            v3.records.zs = v2.records.zs;
            v3.records.forms = v2.records.forms;
            v3.records.scales = new int[v2.records.ids.Length];
            for (int i = 0; i < v2.records.defs.Length; i++)
            {
                v3.records.scales[i] = 0;
            }
            return v3;
        }  
    }
}