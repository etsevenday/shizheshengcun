namespace Survival.Core.State
{
    /// <summary>B63b 书签绑定的对象种类（S14 D9、B63b Q1063 B：当前地面／随身物品中的合法物品与已建成设施）。</summary>
    public static class BookmarkKinds
    {
        /// <summary>单件物品（不可堆叠：工具、锅、水瓶、尸体等），按实例 ID。</summary>
        public const string Piece = "piece";
        /// <summary>可堆叠物，按「所在区＋物品＋卡侧＋原批」（S14 D9 B63b Q1064「堆叠物继续按原所在区域及原批定位」）。</summary>
        public const string Stack = "stack";
        /// <summary>已建成的火堆／柴炉，按火堆设施 ID（D9-01「相邻两座同名火堆不接管对方书签」）。</summary>
        public const string Fire = "fire";
        /// <summary>
        /// B63a1（02 Q1231 A、S14 B63a1「已建成设施从面板标题设书签」）：点卡就开自身面板的已建成设施（遮蔽棚、床垫、自建工坊、公共设施、晾制架、安全屋），
        /// 按设施实例键（GameEngine.FacilityMarksHere）。
        /// </summary>
        public const string Facility = "facility";
    }

    /// <summary>
    /// 一张地图上的一个书签（B63b，S14 D9，存档 65）。Map 是设签时的实际活动地图（当前地面 owner），Slot 1—9。
    /// 物品书签另记绑定时所在区 Zone（随身 carried 或该地图地面）；地面单件被拾入随身后转成原位灰卡（Ghost，B63b Q1064 裁定），At 是灰卡在该地面卡行里的原位（卡片键顺序下标）。
    /// </summary>
    public sealed class MapBookmark
    {
        public string Map { get; set; } = "";
        public int Slot { get; set; }
        public string Kind { get; set; } = BookmarkKinds.Piece;
        /// <summary>物品绑定时所在区：carried 或 Map（该地图地面）；火堆为空。</summary>
        public string Zone { get; set; } = "";
        public int? InstanceId { get; set; }
        /// <summary>物品 ID（灰卡用它的原物件图片与名称）；火堆为空。</summary>
        public string ItemId { get; set; } = "";
        /// <summary>可堆叠物的原卡侧（GameEngine.CardSideOf；普通为 null）。</summary>
        public string? Side { get; set; }
        /// <summary>可堆叠物的原批（GameEngine.BookmarkBatchOf：真实批次键去掉预留段）。</summary>
        public string? Batch { get; set; }
        /// <summary>火堆设施 ID（FireRef.Id）。</summary>
        public string? FireId { get; set; }
        /// <summary>B63a1（02 Q1231 A）：设施书签的设施实例键（GameEngine.FacilityMarksHere；旧档没有这一项为 null）。</summary>
        public string? FacilityKey { get; set; }
        /// <summary>地面单件已被拾入随身：书签只表示原位灰卡（S14 D9 B63b Q1064）。</summary>
        public bool Ghost { get; set; }
        /// <summary>地面单件在该地面卡片顺序（GameEngine.OrderedCards）里最近一次的位置；转成灰卡后即灰卡原位。</summary>
        public int At { get; set; }

        public MapBookmark Clone() => (MapBookmark)MemberwiseClone();
    }
}
