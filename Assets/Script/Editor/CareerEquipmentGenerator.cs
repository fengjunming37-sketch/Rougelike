#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 职业特色装备（头盔 / 护甲 / 饰品），写进装备表（EquipmentTable），只有对应职业能穿。
/// 菜单：Tools/Unit/生成职业装备
///
/// 装备 ID 占 7000–7499，按职业分段（CareerWeaponTableGenerator 管 1000–6999，互不影响）：
///   武士 7000 / 战士 7100 / 游侠 7200 / 法师 7300 / 召唤师 7400
///   每段内：头盔 x01– / 护甲 x31– / 饰品 x61–
/// 重新生成会覆盖这个区间里的条目，区间外的装备不动。
///
/// 外观节点按玩家预制体（UnitPlayer.prefab）现有的换装节点来配：
///   头盔 → 头发节点（玩家没有单独的头盔节点，头盔直接盖住头发）
///   护甲 → 上衣 + 左右臂（袖 / 肩甲），布衣类再加左右鞋节点（袴 / 靴）
///   饰品 → 背部节点（披风 / 背旗 / 箭袋）
/// 部件按 Resources 路径查部件表，部件表重新生成后 ID 变了也能对上。
/// UnitParts/*/CareerSet/ 下是按五个职业专门画的部件图。
/// 同时导出 Assets/CareerEquipmentTable.csv 方便查看。
/// </summary>
public static class CareerEquipmentGenerator
{
    private const string TablePath = "Assets/Resources/EquipmentTable.asset";
    private const string PartTablePath = "Assets/Resources/UnitPartTable.asset";
    private const string CsvPath = "Assets/CareerEquipmentTable.csv";

    private const int ManagedMin = 7000;
    private const int ManagedMax = 7500;   // 不含

    private class Def
    {
        public int id;
        public string tier;
        public string name;
        public string desc;
        public UnitNodeType slot;
        public CareerType career = CareerType.Samurai;
        public int hp, attack, defense;
        public List<KeyValuePair<UnitNodeType, string>> parts = new List<KeyValuePair<UnitNodeType, string>>();

        public Def(int id, UnitNodeType slot, string tier, string name, int hp, int attack, int defense, string desc)
        {
            this.id = id; this.slot = slot; this.tier = tier; this.name = name;
            this.hp = hp; this.attack = attack; this.defense = defense; this.desc = desc;
        }

        public Def For(CareerType c)
        {
            career = c;
            return this;
        }

        public Def Part(UnitNodeType node, string path)
        {
            parts.Add(new KeyValuePair<UnitNodeType, string>(node, path));
            return this;
        }

        // CareerSet 专门画的整套衣服：上衣 + 左右袖 + 左右腿
        public Def Outfit(string pack, string no)
        {
            return Part(UnitNodeType.Body, "UnitParts/Cloth/CareerSet/Cloth_Body_" + pack + "_" + no)
                  .Part(UnitNodeType.SleeveLeft, "UnitParts/Cloth/CareerSet/Cloth_Left_" + pack + "_" + no)
                  .Part(UnitNodeType.SleeveRight, "UnitParts/Cloth/CareerSet/Cloth_Right_" + pack + "_" + no)
                  .Part(UnitNodeType.ShoeLeft, "UnitParts/Pant/CareerSet/Pant_Left_" + pack + "_" + no)
                  .Part(UnitNodeType.ShoeRight, "UnitParts/Pant/CareerSet/Pant_Right_" + pack + "_" + no);
        }

        // 布衣：上衣 + 左右袖
        public Def Cloth(string no)
        {
            return Part(UnitNodeType.Body, "UnitParts/Cloth/ChosunSet/Cloth_Body_" + no)
                  .Part(UnitNodeType.SleeveLeft, "UnitParts/Cloth/ChosunSet/Cloth_Left_" + no)
                  .Part(UnitNodeType.SleeveRight, "UnitParts/Cloth/ChosunSet/Cloth_Right_" + no);
        }

        // 铠甲：胴 + 左右肩甲
        public Def Armor(string no)
        {
            return Part(UnitNodeType.Body, "UnitParts/Armor/ChosunSet/Armor_Body_" + no)
                  .Part(UnitNodeType.SleeveLeft, "UnitParts/Armor/ChosunSet/Armor_Left_" + no)
                  .Part(UnitNodeType.SleeveRight, "UnitParts/Armor/ChosunSet/Armor_Right_" + no);
        }

        // 袴：左右鞋节点（玩家的鞋节点用的就是 Pant 部件）
        public Def Hakama(string no)
        {
            return Part(UnitNodeType.ShoeLeft, "UnitParts/Pant/ChosunSet/Pant_Left_" + no)
                  .Part(UnitNodeType.ShoeRight, "UnitParts/Pant/ChosunSet/Pant_Right_" + no);
        }
    }

    private static List<Def> BuildDefs()
    {
        const UnitNodeType H = UnitNodeType.Helmet;
        const UnitNodeType A = UnitNodeType.Armor;
        const UnitNodeType X = UnitNodeType.Accessory;
        const UnitNodeType Hair = UnitNodeType.Hair;
        const UnitNodeType Back = UnitNodeType.Back;

        return new List<Def>
        {
            // ---------------- 头盔 7001– ----------------
            new Def(7001, H, "普通", "白钵卷", 0, 2, 1,
                "缠在额上的白布条。系紧它的那一刻，心中便只剩下眼前的对手。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_001"),
            new Def(7002, H, "普通", "足轻铁阵笠", 5, 0, 2,
                "足轻们人手一顶的铁笠，能挡流矢，也能当锅煮饭。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_004"),
            new Def(7003, H, "精良", "浪人编笠", 5, 2, 2,
                "压低的笠檐遮住了面容。失去主君的武士，只与刀为伴。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_010"),
            new Def(7004, H, "精良", "朱漆阵笠", 8, 1, 3,
                "朱漆涂就的阵笠，缀着流苏。足轻组头的身份标记。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_009"),
            new Def(7005, H, "稀有", "赤缨筋兜", 10, 1, 4,
                "铆钉排成筋状的铁兜，顶上系着赤色缨绳，冲阵时最为显眼。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_007"),
            new Def(7006, H, "稀有", "忍之头巾", 0, 4, 2,
                "只露双眼的黑头巾。夜色之中，谁也看不清你是谁。")
                .Part(Hair, "UnitParts/Helmet/RetroHeroes/Helmet_Rogue_1"),
            new Def(7007, H, "史诗", "黑漆颊当兜", 15, 2, 6,
                "附有护颊的黑漆兜，侧面垂下的锻铁护住了面门与颈侧。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_006"),
            new Def(7008, H, "史诗", "夜叉鬼角兜", 12, 4, 5,
                "立着一对弯角的鬼面兜。敌人看清它时，往往已经来不及逃了。")
                .Part(Hair, "UnitParts/Helmet/Ver300/New_Helmet_08"),
            new Def(7009, H, "传说", "金箔面颊兜", 20, 3, 8,
                "金箔贴饰、配有面颊的大将兜。据说历代家主皆戴它出阵，从未败退。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_011"),
            new Def(7010, H, "传说", "大将前立兜", 18, 5, 7,
                "金兜之前高高竖起赤色前立，是战场上全军望之而进的旗帜。")
                .Part(Hair, "UnitParts/Helmet/ChosunSet/Helmet_012"),

            // ---------------- 护甲 7031– ----------------
            new Def(7031, A, "普通", "浪人素衣", 10, 1, 2,
                "洗得发白的旧衣与袴。衣上没有家纹，主人也不再效忠任何人。")
                .Cloth("001").Hakama("001"),
            new Def(7032, A, "普通", "足轻胴丸", 10, 0, 3,
                "批量打造的简易胴丸，护住胸腹，足轻上阵的标配。")
                .Armor("002"),
            new Def(7033, A, "精良", "黑纹付羽织袴", 15, 2, 3,
                "黑底白纹的正装羽织，配同色马乘袴。礼装亦是战装。")
                .Cloth("005").Hakama("002"),
            new Def(7034, A, "精良", "绯色阵羽织", 12, 3, 3,
                "罩在铠甲外的绯红阵羽织，让主将在乱军之中一眼可辨。")
                .Cloth("003").Hakama("002"),
            new Def(7035, A, "精良", "腹卷铁甲", 15, 0, 5,
                "从腹部卷裹至背后的铁甲，轻便耐用，深受下级武士喜爱。")
                .Armor("003"),
            new Def(7036, A, "稀有", "影忍装束", 10, 5, 3,
                "深色的忍者装束，消去脚步声，也消去身形。")
                .Cloth("010").Hakama("002"),
            new Def(7037, A, "稀有", "黑金家纹直垂", 20, 2, 6,
                "以金线绣出家纹的黑色直垂，是上级武士出仕时的正装。")
                .Cloth("011").Hakama("002"),
            new Def(7038, A, "史诗", "黑漆当世具足", 30, 3, 9,
                "黑漆铁札层层缀合的当世具足，挡得住铁炮，也挡得住长枪。")
                .Armor("004"),
            new Def(7039, A, "传说", "赤备大铠", 40, 5, 12,
                "通体朱红的大铠。赤备之名一出，敌阵未战先乱。")
                .Armor("005"),

            // ---------------- 饰品 7061– ----------------
            new Def(7061, X, "精良", "赤绳襷", 0, 3, 0,
                "用来束起衣袖的红绳。袖子束起来，挥刀便再无牵绊。")
                .Part(Back, "UnitParts/Back/RetroHeroes/Back_Rogue_1"),
            new Def(7062, X, "稀有", "影走披风", 5, 3, 1,
                "忍者夜行时披的深色斗篷，月光照不到它的边缘。")
                .Part(Back, "UnitParts/Back/RetroHeroes/Back_Rogue_2"),
            new Def(7063, X, "史诗", "赤母衣", 25, 2, 3,
                "背在身后鼓风而起的赤色母衣，能挡住背后射来的流矢。只有精锐使番才有资格背负。")
                .Part(Back, "UnitParts/Back/RetroHeroes/Back_Knight_1"),

            // ---------------- 武士 · 专属新图 ----------------
            new Def(7011, H, "史诗", "月轮前立兜", 14, 4, 5,
                "黑漆兜上立着一弯金色月轮前立，夜战之中也能让部下认出主将。")
                .Part(Hair, "UnitParts/Helmet/CareerSet/Helmet_Samurai_01"),
            new Def(7040, A, "史诗", "红绪胴丸", 28, 4, 8,
                "赤漆小札以黑绪层层缀合，轻便又坚固，是武士最信赖的一领甲。")
                .Outfit("Samurai", "01"),
            new Def(7064, X, "史诗", "旭日指物", 12, 5, 2,
                "插在背后的旭日旗指物。旗在，阵就在。")
                .Part(Back, "UnitParts/Back/CareerSet/Back_Samurai_01"),

            // ---------------- 战士 7100 ----------------
            new Def(7101, H, "史诗", "赤羽铁卫盔", 18, 1, 7,
                "钢铁圆盔顶着一道赤色羽冠，冲锋时如同一团燃烧的火。")
                .Part(Hair, "UnitParts/Helmet/CareerSet/Helmet_Warrior_01").For(CareerType.Warrior),
            new Def(7131, A, "史诗", "铁卫胸甲", 35, 1, 11,
                "精钢胸甲外罩一件绣金十字的赤色罩袍，是王国铁卫的制式装束。")
                .Outfit("Warrior", "01").For(CareerType.Warrior),
            new Def(7161, X, "史诗", "铁卫红披风", 25, 1, 4,
                "边缘镶金的厚重红披风。披上它，就意味着要站在所有人前面。")
                .Part(Back, "UnitParts/Back/CareerSet/Back_Warrior_01").For(CareerType.Warrior),

            // ---------------- 游侠 7200 ----------------
            new Def(7201, H, "史诗", "林行者兜帽", 8, 5, 3,
                "长尾绿兜帽插着一根雀羽，能把人整个藏进树影里。")
                .Part(Hair, "UnitParts/Helmet/CareerSet/Helmet_Ranger_01").For(CareerType.Ranger),
            new Def(7231, A, "史诗", "林行者皮甲", 20, 5, 5,
                "绿色短衣外套鞣皮背心，斜挎着箭带，跑起来悄无声息。")
                .Outfit("Ranger", "01").For(CareerType.Ranger),
            new Def(7261, X, "史诗", "红羽箭袋", 5, 6, 1,
                "斜背的皮革箭袋，满插红白箭羽。箭尽之前，猎物就已倒下。")
                .Part(Back, "UnitParts/Back/CareerSet/Back_Ranger_01").For(CareerType.Ranger),

            // ---------------- 法师 7300 ----------------
            new Def(7301, H, "史诗", "星辉尖帽", 5, 6, 2,
                "缀着金星的宽檐尖帽，帽尖总会朝施法者思考的方向偏去。")
                .Part(Hair, "UnitParts/Helmet/CareerSet/Helmet_Mage_01").For(CareerType.Mage),
            new Def(7331, A, "史诗", "星辉长袍", 15, 7, 3,
                "深蓝长袍以金线收边，据说每一针都缝进了一句咒文。")
                .Outfit("Mage", "01").For(CareerType.Mage),
            new Def(7361, X, "史诗", "星夜斗篷", 8, 6, 1,
                "夜色般的斗篷上散落着金色星点，展开时仿佛披着整片星空。")
                .Part(Back, "UnitParts/Back/CareerSet/Back_Mage_01").For(CareerType.Mage),

            // ---------------- 召唤师 7400 ----------------
            new Def(7401, H, "史诗", "骨角兜帽", 20, 3, 3,
                "紫色兜帽额前烙着一枚发光的契约之眼，两侧伸出兽骨长角。")
                .Part(Hair, "UnitParts/Helmet/CareerSet/Helmet_Summoner_01").For(CareerType.Summoner),
            new Def(7431, A, "史诗", "契约法袍", 38, 3, 4,
                "胸前绣着召唤法印的紫色长袍，腰间系着骨珠串成的腰带。")
                .Outfit("Summoner", "01").For(CareerType.Summoner),
            new Def(7461, X, "史诗", "召唤法阵", 30, 4, 1,
                "在召唤师身后缓缓旋转的青色法阵，异界的生灵正从中注视着这边。")
                .Part(Back, "UnitParts/Back/CareerSet/Back_Summoner_01").For(CareerType.Summoner),
        };
    }

    [MenuItem("Tools/Unit/生成职业装备")]
    public static void Generate()
    {
        UnitPartTable partTable = AssetDatabase.LoadAssetAtPath<UnitPartTable>(PartTablePath);
        if (partTable == null || partTable.entries == null)
        {
            Debug.LogError("职业装备：找不到部件表 " + PartTablePath + "，先执行 Tools/Unit/生成部件表");
            return;
        }

        EquipmentTable table = AssetDatabase.LoadAssetAtPath<EquipmentTable>(TablePath);
        if (table == null)
        {
            Debug.LogError("职业装备：找不到装备表 " + TablePath);
            return;
        }
        if (table.items == null) table.items = new List<EquipmentData>();

        Dictionary<string, int> partIdByPath = new Dictionary<string, int>();
        for (int i = 0; i < partTable.entries.Count; i++)
        {
            UnitPartTable.Entry e = partTable.entries[i];
            if (e != null && !string.IsNullOrEmpty(e.path) && !partIdByPath.ContainsKey(e.path)) partIdByPath.Add(e.path, e.id);
        }

        List<Def> defs = BuildDefs();
        List<EquipmentData> generated = new List<EquipmentData>();
        List<string[]> csvRows = new List<string[]>();
        int missing = 0;

        for (int d = 0; d < defs.Count; d++)
        {
            Def def = defs[d];
            EquipmentData item = new EquipmentData
            {
                id = def.id,
                displayName = def.name,
                description = "【" + def.tier + "】" + def.desc,
                slot = def.slot,
                stats = new EquipStats { maxHp = def.hp, attack = def.attack, defense = def.defense },
            };
            item.careers.Add(def.career);

            List<string> partIds = new List<string>();
            for (int p = 0; p < def.parts.Count; p++)
            {
                int partId;
                if (!partIdByPath.TryGetValue(def.parts[p].Value, out partId))
                {
                    Debug.LogError("职业装备：「" + def.name + "」的部件 " + def.parts[p].Value + " 在部件表里找不到");
                    missing++;
                    continue;
                }
                item.parts.Add(new EquipPart { nodeType = def.parts[p].Key, partId = partId });
                partIds.Add(partId.ToString());
            }

            generated.Add(item);
            csvRows.Add(new[]
            {
                item.id.ToString(), CareerTypeUtil.GetDisplayName(def.career), def.tier, def.name, UnitNodeTypeUtil.GetDisplayName(def.slot),
                def.hp.ToString(), def.attack.ToString(), def.defense.ToString(),
                string.Join(" ", partIds.ToArray()), def.desc
            });
        }

        Undo.RecordObject(table, "生成职业装备");

        List<EquipmentData> kept = new List<EquipmentData>();
        for (int i = 0; i < table.items.Count; i++)
        {
            EquipmentData item = table.items[i];
            if (item == null) continue;
            if (item.id >= ManagedMin && item.id < ManagedMax) continue;
            kept.Add(item);
        }
        kept.AddRange(generated);
        kept.Sort((a, b) => a.id.CompareTo(b.id));
        table.items = kept;
        table.Invalidate();

        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssets();

        WriteCsv(csvRows);

        string msg = "职业装备已生成：" + generated.Count + " 件 → " + TablePath + " / " + CsvPath;
        if (missing > 0) Debug.LogWarning(msg + "（" + missing + " 个部件没找到，见上面的报错）");
        else Debug.Log(msg);
    }

    private static void WriteCsv(List<string[]> rows)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("装备ID,职业,品质,名称,装备位,最大生命,攻击力,防御力,部件ID,描述");
        for (int i = 0; i < rows.Count; i++) sb.AppendLine(string.Join(",", rows[i]));
        File.WriteAllText(CsvPath, sb.ToString(), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(CsvPath);
    }
}
#endif
