using System.Collections.Generic;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B64a 物品卡常态两级类别（S06「2026-11-19 D11 物品卡常态显示两级类别」、A07「2026-11-19 D11 物品卡类别与现有物品归类」）：
    /// 玩家看见「{大类}·{小类}」，按稳定物品 ID 查，一件实物一条；同定义的各实例、批次、品质共用。只是展示，不读也不改燃料白名单、食用、装备槽、
    /// 工具许可、配方、D10 筛选（<see cref="GameEngine.ShelfCategory"/>）与存档。
    /// 表照 A07「当前配置逐项映射」逐行抄（181 项），加「已裁定新增与运行时状态」的水瓶 water_bottle →「容器·储水」（D6）。
    /// 腐败转换后实物已是 spoiled_matter，读「废弃物·腐败物」；未鉴定与已鉴定活性物质同一 ID，共用「特殊物品·活性物质」。
    /// 新增物品录入目录时须同次补一行（测试 B64aCardClassTests 对照配置逐项核对）。
    /// </summary>
    public static class ItemCardClass
    {
        private static readonly (string Label, string[] Ids)[] Table =
        {
            ("食材·鲜果", new[] { "berry" }),
            ("食材·根茎", new[] { "raw_root" }),
            ("食材·谷物", new[] { "grain" }),
            ("食材·生肉", new[] { "raw_meat" }),
            ("食材·调味", new[] { "salt", "cooking_oil" }),
            ("食材·菜肴", new[] { "cooked_root", "boiled_root", "cooked_meat", "boiled_meat", "root_porridge", "meat_stew", "grain_cake", "fried_root", "stew_portion" }),
            ("食材·罐藏", new[] { "canned_food", "canned_beans" }),
            ("食材·干制", new[] { "dried_meat", "dried_berries" }),
            ("食材·果酱", new[] { "berry_jam" }),
            ("食材·口粮", new[] { "trail_ration", "hardtack", "expedition_bar" }),
            ("食材·饮品", new[] { "herbal_drink" }),
            ("水·净水", new[] { "clean_water" }),
            ("水·脏水", new[] { "dirty_water" }),
            ("容器·炊具", new[] { "pot" }),
            // A07 D11「已裁定新增与运行时状态」：D6 水瓶（空水瓶、瓶装脏水、瓶装净水共用）
            ("容器·储水", new[] { "ration_canteen", "water_bottle" }),
            ("燃料·固体燃料", new[] { "charcoal" }),
            ("材料·木料", new[] { "wood", "plank" }),
            ("材料·纤维", new[] { "fiber", "thread", "ballistic_fiber" }),
            ("材料·布料", new[] { "cloth", "canvas" }),
            ("材料·绳索", new[] { "rope" }),
            ("材料·石材", new[] { "stone" }),
            ("材料·矿料", new[] { "iron_ore" }),
            ("材料·金属", new[] { "scrap", "iron_plate", "steel", "metal_tube", "spring" }),
            ("材料·皮料", new[] { "hide", "leather" }),
            ("材料·通用件", new[] { "parts", "fastener", "precision_parts" }),
            ("材料·军械件", new[] { "weapon_parts" }),
            ("材料·橡塑", new[] { "rubber", "plastic" }),
            ("材料·电气件", new[] { "wire", "electronics", "cable_bundle" }),
            ("材料·电源", new[] { "battery" }),
            ("材料·胶剂", new[] { "adhesive" }),
            ("材料·润滑", new[] { "oil" }),
            ("材料·陶材", new[] { "clay", "ceramic_shell" }),
            ("材料·滤材", new[] { "filter_media", "filter_cartridge" }),
            ("材料·医药原料", new[] { "antiviral_precursor", "lab_reagent" }),
            ("医疗·草药", new[] { "herb", "herb_extract" }),
            ("医疗·药品", new[] { "antibiotics", "antiviral_cure", "antidiarrheal_powder", "emergency_tonic" }),
            ("医疗·敷料", new[] { "bandage", "medical_gauze", "sterile_bandage", "compression_bandage" }),
            ("医疗·急救", new[] { "first_aid_pack" }),
            ("医疗·消毒", new[] { "disinfectant" }),
            ("医疗·补液", new[] { "saline", "oral_rehydration" }),
            ("工具·切割", new[] { "stone_knife" }),
            ("工具·砍伐", new[] { "hatchet" }),
            ("工具·点火", new[] { "lighter" }),
            ("工具·净水", new[] { "water_filter" }),
            ("工具·照明", new[] { "hand_lamp" }),
            ("用品·点火", new[] { "fire_starter" }),
            ("用品·净水", new[] { "purification_tablet" }),
            ("用品·清洁", new[] { "soap", "cleaning_wipe" }),
            ("用品·维修", new[] { "repair_kit", "gun_service_kit", "repair_patch", "field_patch", "field_patch_green", "field_patch_blue" }),
            ("用品·露营", new[] { "field_bedroll", "field_tarp", "folding_stove" }),
            ("用品·战术", new[] { "flash_marker", "brace_pack", "rally_patch" }),
            ("武器·刀剑", new[] { "kitchen_knife", "machete", "guard_sword" }),
            ("武器·钝器", new[] { "crowbar", "wooden_club", "steel_mace", "shock_baton" }),
            ("武器·斧", new[] { "fire_axe", "breach_axe", "rescue_axe" }),
            ("武器·长柄", new[] { "wooden_spear", "metal_spear", "pike", "barbed_spear" }),
            ("武器·弓", new[] { "wooden_bow", "recurve_bow", "hunter_bow" }),
            ("武器·弩", new[] { "crossbow", "repeater_crossbow" }),
            ("武器·手枪", new[] { "pistol", "service_pistol" }),
            ("武器·霰弹枪", new[] { "shotgun" }),
            ("武器·步枪", new[] { "rifle", "marksman_rifle" }),
            ("装备·盾牌", new[] { "wooden_shield", "scrap_shield", "riot_shield", "rescue_shield" }),
            ("装备·指挥器材", new[] { "signal_whistle", "signal_flag", "field_radio", "command_terminal" }),
            ("装备·救护器材", new[] { "field_medkit", "trauma_bag", "rescue_medkit", "triage_kit" }),
            ("装备·护甲", new[] { "padded_vest", "leather_armor", "scrap_armor", "guard_armor", "scout_armor", "heavy_armor", "medic_armor", "balanced_armor" }),
            ("装备·饰品", new[] { "steady_ring", "swift_pendant", "guard_badge", "hunter_token", "focus_lens", "aid_badge", "resolve_medal", "tactics_watch" }),
            ("装备·手部", new[] { "knuckle_wraps", "gather_gloves" }),
            ("装备·上装", new[] { "work_shirt", "forage_jacket", "scavenge_vest", "craft_coat", "rest_coat", "expedition_coat" }),
            ("装备·下装", new[] { "work_trousers", "trail_trousers", "utility_trousers", "reinforced_trousers", "recovery_trousers", "expedition_trousers" }),
            ("装备·专业配件", new[] { "route_compass", "filter_token", "repair_manual", "medical_notes", "ration_pouch" }),
            ("弹药·箭矢", new[] { "arrow", "bolt" }),
            ("弹药·枪弹", new[] { "ammo_9mm", "shell_12g", "ammo_rifle" }),
            ("尸体·兽类", new[] { "carcass_feral_dog", "carcass_wolf", "carcass_boar", "carcass_stag" }),
            ("特殊物品·活性物质", new[] { "active_substance_white_unidentified" }),
            ("废弃物·腐败物", new[] { "spoiled_matter" }),
        };

        private static readonly Dictionary<string, string> ById = Build();

        private static Dictionary<string, string> Build()
        {
            var d = new Dictionary<string, string>();
            foreach (var (label, ids) in Table)
                foreach (var id in ids)
                    d.Add(id, label);   // 同一 ID 出现两次直接抛错（一件实物只一条）
            return d;
        }

        /// <summary>物品的常态类别「{大类}·{小类}」；表里没有（非物品对象、未录入）为 null，界面不画这一行。</summary>
        public static string? Of(string itemId) => ById.TryGetValue(itemId, out var v) ? v : null;

        /// <summary>表里全部物品 ID（测试对照配置用）。</summary>
        public static IEnumerable<string> Ids => ById.Keys;
    }
}
