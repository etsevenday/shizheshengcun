using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B63b 地图书签（内核）：S14「D9 每张地图独立的 1—9 书签」整节与「B63b Q1063、Q1064 裁定」「B63b 验收」、验收表 D9-01／D9-02；
/// 02 Q1063（选 B：地面／随身合法物品与已建成设施）、Q1064（地面单件拾入随身留原位灰卡；堆叠物认原区原批）、Q1065 A（一卡一号、同号显式覆盖）。
/// 期望写字面量并注明出处；起点用 CreateItems／DebugTeleport／Start+Run 造，结果经 SetBookmark／RemoveBookmark／FindBookmark 与真实拾取请求得到。
/// </summary>
public class B63bBookmarkTests : TestBase
{
    /// <summary>营地（新局起点）地面与随身清空。</summary>
    private GameState Camp()
    {
        var s = New();
        s.Items.RemoveAll(i => i.Owner == s.Ground || i.IsCarried);
        s.Layout.Clear();
        return s;
    }

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static GameState Reload(GameState s) => SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);

    private static BookmarkTarget StackTarget(GameEngine e, ItemInstance i) =>
        BookmarkTarget.Stack(i.Owner, i.ItemId, e.CardSideOf(i), GameEngine.BookmarkBatchOf(i));

    // ───────────── D9-01 各图独立、重载保留 ─────────────

    /// <summary>
    /// D9-01：两个地图分别设 1 号，返回各图按 1 选中各自绑定的真卡；重载保留。S14 D9「同号在其他地图仍可单独设置」「本局以真实活动地图身份保存」。
    /// </summary>
    [Test]
    public void D9_01_TwoMapsSlotOne_EachFindsOwnCard_SurvivesReload()
    {
        var s = Camp();
        var campMap = s.Ground;
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Piece(knife)));
        E.DebugTeleport(s, "stream");
        Assert.That(s.Ground, Is.Not.EqualTo(campMap), "起点：换到另一张地图");
        Assert.That(E.FindBookmark(s, 1).Find, Is.EqualTo(BookmarkFind.Empty), "S14 D9：另一张地图的 1 号是自己的空位");
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Piece(axe)));

        var t = Reload(s);
        var here = E.FindBookmark(t, 1);
        Assert.That((here.Find, here.Item?.InstanceId), Is.EqualTo((BookmarkFind.Found, (int?)axe.InstanceId)), "D9-01：本图 1 号选中本图的斧");
        E.DebugTeleport(t, "camp");
        var back = E.FindBookmark(t, 1);
        Assert.That((back.Find, back.Item?.InstanceId), Is.EqualTo((BookmarkFind.Found, (int?)knife.InstanceId)), "D9-01：回营地按 1 选中营地的石刀");
        Assert.That(t.Bookmarks.Count, Is.EqualTo(2), "两图各一条");
    }

    /// <summary>D9-01「相邻两座同名火堆不接管对方书签」：同区两座野外火堆，给第二座设 3 号；第二座拆走（这里直接从列表删掉）后 3 号无法定位，不改指第一座。</summary>
    [Test]
    public void D9_01_TwoSameNameFires_NoTakeover()
    {
        var s = New();
        E.DebugTeleport(s, "w19_survey");
        s.WorldEnemies.RemoveAll(w => w.LocationId == "w19_survey");
        for (var k = 0; k < 2; k++)
        {
            // 野外火堆配方：石4、木2（同 B57aMultiFireTests.BuildWildFire）
            E.CreateItems(s, "stone", 4, s.Ground);
            E.CreateItems(s, "wood", 2, s.Ground);
            Start(s, ActionRequest.Craft("wild_fixed_fire", null, null, 1));
            Run(s);
        }
        var fires = E.FiresIn(s, s.Ground).ToList();
        Assert.That(fires.Count, Is.EqualTo(2), "起点：同区两座火堆");
        Assert.That(fires.Select(f => CardStates.FireName(f.Fac)).Distinct().Single(), Is.EqualTo("火堆"), "两座同名");
        Ok(E.SetBookmark(s, 3, BookmarkTarget.Fire(fires[1].Id)));
        Assert.That(E.FindBookmark(s, 3).FireId, Is.EqualTo(fires[1].Id), "绑的是第二座");
        Ok(E.SetBookmark(s, 4, BookmarkTarget.Fire(fires[0].Id)));
        Assert.That(E.FindBookmark(s, 4).FireId, Is.EqualTo(fires[0].Id), "配对：第一座各自一号");

        E.FacOf(s, s.Ground)!.ExtraFires.Clear();
        Assert.That(E.FindBookmark(s, 3).Find, Is.EqualTo(BookmarkFind.Lost), "S14 D9「目标……已失效时不跳到同名新卡」");
        Assert.That(E.FindBookmark(s, 4).FireId, Is.EqualTo(fires[0].Id), "另一座的书签不受影响");
    }

    // ───────────── 设、覆盖、移除（S14 D9、Q1065 A） ─────────────

    /// <summary>S14 D9「允许显式覆盖同号或『移除书签』」；02 Q1065 A「一张卡只占一个号，设新号时自动移走旧号」。</summary>
    [Test]
    public void Set_OverwriteSameSlot_OneCardOneSlot_Remove()
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(knife)));
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(axe)));
        Assert.That(E.FindBookmark(s, 2).Item?.InstanceId, Is.EqualTo(axe.InstanceId), "同号显式覆盖");
        Assert.That(E.BookmarkSlotOf(s, BookmarkTarget.Piece(knife)), Is.Null, "被覆盖的石刀不再占号");

        Ok(E.SetBookmark(s, 5, BookmarkTarget.Piece(axe)));
        Assert.That(E.BookmarksHere(s).Select(b => b.Slot), Is.EqualTo(new[] { 5 }), "Q1065 A：斧换到 5 号，原 2 号移走");
        Assert.That(E.FindBookmark(s, 2).Find, Is.EqualTo(BookmarkFind.Empty));

        Ok(E.RemoveBookmark(s, 5));
        Assert.That(E.FindBookmark(s, 5).Find, Is.EqualTo(BookmarkFind.Empty), "移除书签后是空位");
        Assert.That(E.RemoveBookmark(s, 5).Reason, Is.EqualTo("书签5未设置。"), "S14 D9 原句：空位");
    }

    /// <summary>S14 D9 1—9 号：0 与 10 不收。</summary>
    [TestCase(0)]
    [TestCase(10)]
    public void Set_SlotOutOfRange_Rejected(int slot)
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        Assert.That(E.SetBookmark(s, slot, BookmarkTarget.Piece(knife)).Ok, Is.False);
        Assert.That(s.Bookmarks.Count, Is.EqualTo(0));
        Ok(E.SetBookmark(s, 9, BookmarkTarget.Piece(knife)));   // 配对：9 号收
    }

    /// <summary>
    /// B63b Q1063 B：入口只向当前地面、随身物品里的合法物品与已建成设施开放——锅里的东西、别处地面的物品不可设；营地火堆（已建成）可设。
    /// </summary>
    [Test]
    public void Q1063_OnlyGroundCarriedItemsAndBuiltFire()
    {
        var s = Camp();
        var pot = E.CreateItems(s, "pot", 1, s.Ground).Single();
        var inPot = E.CreateItems(s, "raw_root", 1, ItemInstance.ContainerOwner(pot.InstanceId)).Single();
        Assert.That(E.BookmarkBlocked(s, BookmarkTarget.Piece(inPot)), Is.Not.Null, "锅里的食材不在地面／随身卡行");
        var away = E.CreateItems(s, "stone_knife", 1, "stream").Single();
        Assert.That(E.BookmarkBlocked(s, BookmarkTarget.Piece(away)), Is.Not.Null, "别处地面");
        Assert.That(E.SetBookmark(s, 1, BookmarkTarget.Piece(away)).Ok, Is.False);
        // 配对：当前地面的锅、随身石刀、营地火堆可设
        Assert.That(E.BookmarkBlocked(s, BookmarkTarget.Piece(pot)), Is.Null);
        var carried = E.CreateItems(s, "stone_knife", 1, ItemInstance.Carried).Single();
        Assert.That(E.BookmarkBlocked(s, BookmarkTarget.Piece(carried)), Is.Null);
        var fire = E.FiresIn(s, s.Ground).First();
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Fire(fire.Id)));
        Assert.That(E.FindBookmark(s, 1).Find, Is.EqualTo(BookmarkFind.Found), "B63b 验收：点开已建成火堆可设置书签");
        Assert.That(E.BookmarkName(s, E.BookmarkAt(s, 1)!), Is.EqualTo("火堆"));
    }

    // ───────────── 失效、跨区与同名新批（S14 D9、Q1064） ─────────────

    /// <summary>S14 D9「目标跨区……时不跳到同名新卡」：随身石刀设 1 号后放到地面 → 无法定位；地面另有同名石刀也不接管。拿回随身又能定位（同一实物、同区）。</summary>
    [Test]
    public void CarriedPiece_DroppedCrossZone_Lost_NoSameName()
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, ItemInstance.Carried).Single();
        E.CreateItems(s, "stone_knife", 1, s.Ground);
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Piece(knife)));
        Assert.That(E.FindBookmark(s, 1).Find, Is.EqualTo(BookmarkFind.Found), "配对：设好时能定位");
        Ok(E.DoInstant(s, InstantRequest.Drop(knife.InstanceId, 1)));
        Assert.That(E.FindBookmark(s, 1).Find, Is.EqualTo(BookmarkFind.Lost), "跨区（随身→地面）");
        Assert.That(s.Bookmarks.Single().Ghost, Is.False, "随身设的书签不留灰卡（灰卡只给地面单件被拾起）");
        Ok(E.DoInstant(s, InstantRequest.Pickup(knife.InstanceId, 1)));
        Assert.That(E.FindBookmark(s, 1).Item?.InstanceId, Is.EqualTo(knife.InstanceId));
    }

    /// <summary>
    /// B63b Q1064「堆叠物继续按原所在区域及原批定位，原批用完或移出该区域后失效，同名新批不接管」：地面野果两批（到期不同）给早批设 4 号；
    /// 拾一部分仍在；整批拾走后无法定位，地面另一批同名野果不接管。
    /// </summary>
    [Test]
    public void Stack_OriginalBatchOnly()
    {
        var s = Camp();
        var early = E.CreateItems(s, "berry", 3, s.Ground).Single();
        early.ExpiresAt = s.GameMinute + 360;
        var late = E.CreateItems(s, "berry", 5, s.Ground).Single();
        Assert.That(early.ExpiresAt, Is.Not.EqualTo(late.ExpiresAt), "起点：两批");
        Ok(E.SetBookmark(s, 4, StackTarget(E, early)));
        Ok(E.DoInstant(s, InstantRequest.Pickup(early.InstanceId, 1)));
        var hit = E.FindBookmark(s, 4);
        Assert.That((hit.Find, hit.Item?.ExpiresAt, hit.Item?.Owner), Is.EqualTo((BookmarkFind.Found, early.ExpiresAt, s.Ground)), "原批还剩 2 份在地面");
        Ok(E.DoInstant(s, InstantRequest.Pickup(early.InstanceId, 2)));
        Assert.That(E.FindBookmark(s, 4).Find, Is.EqualTo(BookmarkFind.Lost), "原批移出地面后失效，同名另一批不接管");
        Assert.That(s.Items.Any(i => i.Owner == s.Ground && i.ItemId == "berry"), Is.True, "地面仍有同名野果（另一批）");
    }

    // ───────────── 灰卡（B63b Q1064 裁定与验收） ─────────────

    /// <summary>
    /// B63b 验收：给地面的一把斧头设 2 号，把斧头捡进随身。同一地点按 2 定位到地面那张灰卡（Ghost），随身只有实际捡起的一把斧头；移除 2 号后灰卡消失。
    /// 灰卡原位：手排「石刀、斧、木材」里的第 2 张（下标 1）。
    /// </summary>
    [Test]
    public void Acceptance_AxePickedUp_GhostAtOriginalSpot_RemoveClears()
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        E.CreateItems(s, "wood", 2, s.Ground);
        s.Layout[s.Ground] = new List<string> { $"{s.Ground}|stone_knife|{knife.InstanceId}", $"{s.Ground}|hatchet|{axe.InstanceId}", $"{s.Ground}|wood" };
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(axe)));
        Assert.That(E.FindBookmark(s, 2).Find, Is.EqualTo(BookmarkFind.Found), "配对：拾起前定位到实物");
        Ok(E.DoInstant(s, InstantRequest.Pickup(axe.InstanceId, 1)));

        var hit = E.FindBookmark(s, 2);
        Assert.That((hit.Find, hit.Item), Is.EqualTo((BookmarkFind.Ghost, (ItemInstance?)null)), "按 2 定位原位灰卡，不跳到随身实物");
        Assert.That(hit.Mark!.At, Is.EqualTo(1), "灰卡在原手排第 2 张的位置");
        Assert.That(s.Items.Count(i => i.IsCarried && i.ItemId == "hatchet"), Is.EqualTo(1), "随身只有实际捡起的一把");
        Assert.That(s.Items.Count(i => i.ItemId == "hatchet"), Is.EqualTo(1), "灰卡与实际物品库存无关");
        Assert.That(E.BookmarkSlotOf(s, BookmarkTarget.Piece(axe)), Is.Null, "灰卡不再指着随身实物（随身斧可另设号）");
        Assert.That(Reload(s).Bookmarks.Single().Ghost, Is.True, "重载保留灰卡");

        Ok(E.RemoveBookmark(s, 2));
        Assert.That(E.BookmarksHere(s), Is.Empty, "移除 2 号后灰卡消失");
    }

    /// <summary>没有手排时灰卡原位取最近一次记下的位置：配置顺序（先堆叠物后工具）木材、石刀、斧 → 斧在下标 2。覆盖同号时灰卡一并撤下（S14 D9 B63b Q1064「移除或覆盖书签时撤下对应灰卡」）。</summary>
    [Test]
    public void Ghost_NaturalOrder_Position_OverwriteClears()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 2, s.Ground);
        E.CreateItems(s, "stone_knife", 1, s.Ground);
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        Assert.That(E.OrderedCards(s, s.Ground).IndexOf($"{s.Ground}|hatchet|{axe.InstanceId}"), Is.EqualTo(2), "起点：配置顺序里斧在第 3 张");
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(axe)));
        Ok(E.DoInstant(s, InstantRequest.Pickup(axe.InstanceId, 1)));
        Assert.That((E.BookmarkAt(s, 2)!.Ghost, E.BookmarkAt(s, 2)!.At), Is.EqualTo((true, 2)));
        var wood = s.Items.First(i => i.Owner == s.Ground && i.ItemId == "wood");
        Ok(E.SetBookmark(s, 2, StackTarget(E, wood)));
        Assert.That(E.FindBookmark(s, 2).Find, Is.EqualTo(BookmarkFind.Found), "覆盖后 2 号指木材，灰卡撤下");
        Assert.That(s.Bookmarks.Count(b => b.Ghost), Is.EqualTo(0));
    }

    /// <summary>02 本批次要问题 A：灰卡对应的斧放回设签地面（同一实物回到原区）后，书签恢复指向这把实物、灰卡不再显示。</summary>
    [Test]
    public void Ghost_PutBackOnSameGround_PointsAtRealAgain()
    {
        var s = Camp();
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(axe)));
        Ok(E.DoInstant(s, InstantRequest.Pickup(axe.InstanceId, 1)));
        Assert.That(E.FindBookmark(s, 2).Find, Is.EqualTo(BookmarkFind.Ghost), "配对：拾起后是灰卡");
        Ok(E.DoInstant(s, InstantRequest.Drop(axe.InstanceId, 1)));
        var hit = E.FindBookmark(s, 2);
        Assert.That((hit.Find, hit.Item?.InstanceId), Is.EqualTo((BookmarkFind.Found, (int?)axe.InstanceId)));
    }

    /// <summary>D9-02「已失效卡不触发物品处理」、S14 D9「动作只查看，0分钟、无移动」：查找不改任何状态（存档文本不变、时间不动）。</summary>
    [Test]
    public void Find_IsReadOnly()
    {
        var s = Camp();
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(axe)));
        E.UpdateFlags(s);
        var before = SaveSerializer.Serialize(s);
        for (var n = 1; n <= GameEngine.BookmarkSlots; n++) E.FindBookmark(s, n);
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before));
    }

    // ───────────── 旧档 ─────────────

    /// <summary>S14 D9「旧档无书签就以各图九个空位开始」：存档 64（没有 Bookmarks 字段）读入后升到 65，书签表为空，1—9 号都是空位；65 读档保留已设书签。</summary>
    [Test]
    public void Migrate64To65_NineEmptySlotsPerMap()
    {
        var s = Camp();
        var json = JObject.Parse(SaveSerializer.Serialize(s));
        json["SchemaVersion"] = "64";
        json.Remove("Bookmarks");
        var t = SaveSerializer.Deserialize(json.ToString(), Cfg);
        Assert.That(t.SchemaVersion, Is.EqualTo("65"));
        Assert.That(t.Bookmarks, Is.Not.Null);
        Assert.That(t.Bookmarks.Count, Is.EqualTo(0));
        var finds = Enumerable.Range(1, 9).Select(n => E.FindBookmark(t, n).Find).ToList();
        Assert.That(finds.Count, Is.EqualTo(9));
        Assert.That(finds.All(f => f == BookmarkFind.Empty), Is.True, "九个空位");

        var axe = E.CreateItems(t, "hatchet", 1, t.Ground).Single();
        Ok(E.SetBookmark(t, 7, BookmarkTarget.Piece(axe)));
        Assert.That(Reload(t).Bookmarks.Select(b => (b.Map, b.Slot, b.InstanceId)), Is.EqualTo(new[] { (t.Ground, 7, (int?)axe.InstanceId) }), "配对：当前版本读档保留");
    }
}
