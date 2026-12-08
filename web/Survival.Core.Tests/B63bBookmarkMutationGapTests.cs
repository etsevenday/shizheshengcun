using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B63b 变异测试补测（21ca296d..ab17ff1b 存活／无覆盖）：书签原句、不能设的原因、堆叠物身份匹配、同原批多堆的取法、各图独立的查号与移除、
/// 随身堆叠物书签、对象名（水瓶三态、柴炉、已鉴定分卡、灰卡）、整局复制保留书签。期望写字面量并注明出处；起点用 CreateItems／DebugTeleport／Start+Run 造。
/// </summary>
public class B63bBookmarkMutationGapTests : TestBase
{
    private GameState Camp()
    {
        var s = New();
        s.Items.RemoveAll(i => i.Owner == s.Ground || i.IsCarried);
        s.Layout.Clear();
        return s;
    }

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static BookmarkTarget StackTarget(GameEngine e, ItemInstance i) =>
        BookmarkTarget.Stack(i.Owner, i.ItemId, e.CardSideOf(i), GameEngine.BookmarkBatchOf(i));

    /// <summary>S14 D9 原句「书签{n}未设置。」「书签{n}的对象当前无法定位。」、读屏「书签{n}，{对象名}」；02 Q1065 文案子项暂用 A 句「书签{n}」。</summary>
    [Test]
    public void Copy_SpecSentences()
    {
        Assert.That(BookmarkCopy.Empty(3), Is.EqualTo("书签3未设置。"));
        Assert.That(BookmarkCopy.Lost(3), Is.EqualTo("书签3的对象当前无法定位。"));
        Assert.That(BookmarkCopy.Aria(2, "简易斧"), Is.EqualTo("书签2，简易斧"));
        Assert.That(BookmarkCopy.Tag(7), Is.EqualTo("书签7"));
        Assert.That(BookmarkCopy.Help, Is.EqualTo("在当前地图按 1—9，可选中对应书签里的卡片。"));
    }

    /// <summary>
    /// 不能设的原因（开发记录 B63b.4 暂用：内核拒绝句，只防过时请求）与 B63b Q1063 B 入口范围：堆叠物当单件、已不存在的单件、别处地面的单件和堆叠物、
    /// 原批已不在的堆叠物、不存在或不在本区的火堆都拒绝；号越界拒绝。配对：当前地面与随身的堆叠物可设。
    /// </summary>
    [Test]
    public void Blocked_Reasons_Exact()
    {
        var s = Camp();
        var wood = E.CreateItems(s, "wood", 3, s.Ground).Single();
        Assert.That(E.BookmarkBlocked(s, BookmarkTarget.Piece(wood)), Is.EqualTo("没有这件物品"), "堆叠物不按单件设");
        var gone = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        var goneTarget = BookmarkTarget.Piece(gone);
        s.Items.Remove(gone);
        Assert.That(E.BookmarkBlocked(s, goneTarget), Is.EqualTo("没有这件物品"), "单件已不在");
        var away = E.CreateItems(s, "stone_knife", 1, "stream").Single();
        Assert.That(E.BookmarkBlocked(s, BookmarkTarget.Piece(away)), Is.EqualTo("只能给随身或当前地面的物品设书签"));
        var awayWood = E.CreateItems(s, "wood", 2, "stream").Single();
        Assert.That(E.BookmarkBlocked(s, StackTarget(E, awayWood)), Is.EqualTo("只能给随身或当前地面的物品设书签"), "别处地面的堆叠物");
        var oldBatch = BookmarkTarget.Stack(s.Ground, "wood", null, "no-such-batch");
        Assert.That(E.BookmarkBlocked(s, oldBatch), Is.EqualTo("没有这件物品"), "原批已不在");
        Assert.That(E.SetBookmark(s, 1, oldBatch).Ok, Is.False);
        Assert.That(E.BookmarkBlocked(s, BookmarkTarget.Fire("no-such-fire")), Is.EqualTo("这里没有这座火堆"));
        Assert.That(E.SetBookmark(s, 0, StackTarget(E, wood)).Reason, Is.EqualTo("书签号无效"));
        Assert.That(s.Bookmarks.Count, Is.EqualTo(0), "以上都没设上");

        // 配对：当前地面、随身的堆叠物可设
        Assert.That(E.BookmarkBlocked(s, StackTarget(E, wood)), Is.Null);
        var carried = E.CreateItems(s, "wood", 2, ItemInstance.Carried).Single();
        Assert.That(E.BookmarkBlocked(s, StackTarget(E, carried)), Is.Null);
    }

    /// <summary>
    /// B63b Q1064「堆叠物继续认原批及其所在区域，同名新批不能接管」＋02 Q1065 A 一卡一号：堆叠物书签只认同区同物品同卡侧同原批——
    /// 同一批拾一份进随身（同到期）、地面同名另一批、地面别的物品都不是这张卡；同一张卡换号时旧号移走。
    /// </summary>
    [Test]
    public void Stack_Identity_ZoneItemBatch_OneSlot()
    {
        var s = Camp();
        var early = E.CreateItems(s, "berry", 3, s.Ground).Single();
        early.ExpiresAt = s.GameMinute + 360;
        var late = E.CreateItems(s, "berry", 5, s.Ground).Single();
        var wood = E.CreateItems(s, "wood", 2, s.Ground).Single();
        var target = StackTarget(E, early);
        Ok(E.SetBookmark(s, 4, target));
        Assert.That(E.BookmarkSlotOf(s, target), Is.EqualTo(4), "Q1065 A：已设的卡读出「书签4」");
        Ok(E.DoInstant(s, InstantRequest.Pickup(early.InstanceId, 1)));
        var carriedPart = s.Items.Single(i => i.IsCarried && i.ItemId == "berry");
        Assert.That(GameEngine.BookmarkBatchOf(carriedPart), Is.EqualTo(target.Batch), "起点：随身那份与地面原批同批");
        Assert.That(E.BookmarkSlotOf(s, StackTarget(E, carriedPart)), Is.Null, "同批但在随身：不是这张卡（认所在区）");
        Assert.That(E.BookmarkSlotOf(s, StackTarget(E, late)), Is.Null, "地面同名另一批不接管");
        Assert.That(E.BookmarkSlotOf(s, StackTarget(E, wood)), Is.Null, "地面别的物品");

        Ok(E.SetBookmark(s, 6, target));
        Assert.That(E.BookmarksHere(s).Select(b => b.Slot), Is.EqualTo(new[] { 6 }), "Q1065 A：同一张卡换到 6 号，原 4 号移走");
    }

    /// <summary>
    /// 开发假设 B63b.3 第 3 条「查找时同原批多堆优先取未预留的、再按实例号」：同一批野果分三堆（实例号最小的一堆被预留，另两堆未预留），
    /// 按号选中的是未预留里实例号小的那堆。
    /// </summary>
    [Test]
    public void Stack_SameBatchPiles_PrefersUnreservedThenLowestId()
    {
        var s = Camp();
        var a = E.CreateItems(s, "berry", 6, s.Ground).Single();
        a.Count = 2;
        var b = a.Clone(); b.InstanceId = s.NextInstanceId++;
        var c = a.Clone(); c.InstanceId = s.NextInstanceId++;
        s.Items.Add(b);
        s.Items.Add(c);
        a.ReservedBy = 77;   // 只造起点：最小实例号的一堆被预留
        Assert.That(new[] { a, b, c }.Select(GameEngine.BookmarkBatchOf).Distinct().Count(), Is.EqualTo(1), "起点：三堆同一原批");
        Assert.That(a.InstanceId < b.InstanceId && b.InstanceId < c.InstanceId, Is.True);
        Ok(E.SetBookmark(s, 2, StackTarget(E, b)));
        var hit = E.FindBookmark(s, 2);
        Assert.That((hit.Find, hit.Item?.InstanceId), Is.EqualTo((BookmarkFind.Found, (int?)b.InstanceId)));
    }

    /// <summary>B63b Q1064「堆叠物继续按原所在区域及原批定位」：随身的木材设 5 号，按 5 选中随身那堆。</summary>
    [Test]
    public void CarriedStack_Found()
    {
        var s = Camp();
        var wood = E.CreateItems(s, "wood", 2, ItemInstance.Carried).Single();
        Ok(E.SetBookmark(s, 5, StackTarget(E, wood)));
        var hit = E.FindBookmark(s, 5);
        Assert.That((hit.Find, hit.Item?.InstanceId), Is.EqualTo((BookmarkFind.Found, (int?)wood.InstanceId)));
    }

    /// <summary>
    /// S14 D9「同号在其他地图仍可单独设置」「主界面当前实际活动地图提供书签 1—9」：随身打火器在营地设 3 号，到溪流后它在这里不算已设（可另设号）；
    /// 在溪流移除 3 号（这里是空位）不动营地的 3 号；溪流自己的号互不影响。
    /// </summary>
    [Test]
    public void PerMap_SlotOfAndRemove_DoNotCrossMaps()
    {
        var s = Camp();
        var lighter = E.CreateItems(s, "lighter", 1, ItemInstance.Carried).Single();
        Ok(E.SetBookmark(s, 3, BookmarkTarget.Piece(lighter)));
        Assert.That(E.BookmarkSlotOf(s, BookmarkTarget.Piece(lighter)), Is.EqualTo(3), "配对：营地读出 3 号");
        E.DebugTeleport(s, "stream");
        Assert.That(E.BookmarkSlotOf(s, BookmarkTarget.Piece(lighter)), Is.Null, "溪流：这张卡在本图没有号");
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Piece(knife)));
        Assert.That(E.RemoveBookmark(s, 3).Ok, Is.False, "溪流的 3 号本来就空");
        Assert.That(E.FindBookmark(s, 1).Find, Is.EqualTo(BookmarkFind.Found), "溪流 1 号不受影响");
        E.DebugTeleport(s, "camp");
        Assert.That(E.FindBookmark(s, 3).Item?.InstanceId, Is.EqualTo(lighter.InstanceId), "营地 3 号还在");
    }

    /// <summary>开发假设 B63b.3 第 6／7 条与 02 Q1221 A：本图已设的号按号码从小到大列（数字层、底栏按钮同此顺序）。</summary>
    [Test]
    public void BookmarksHere_OrderedBySlot()
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 8, BookmarkTarget.Piece(knife)));
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(axe)));
        Assert.That(E.BookmarksHere(s).Select(b => b.Slot), Is.EqualTo(new[] { 2, 8 }));
    }

    /// <summary>
    /// 对象名（读屏「书签{n}，{对象名}」，S14 D9；开发记录 B63b.4「单件读卡面名（水瓶读三态名）……对象已不在时用设签时的物品名」）：
    /// 地面空水瓶读「空水瓶」（S14 D6-01「同一实例显示空水瓶」）；拾进随身成灰卡后读设签时的物品名「水瓶」（配置 water_bottle.name）。
    /// </summary>
    [Test]
    public void Name_Bottle_LiveThenGhost()
    {
        var s = Camp();
        var bottle = E.CreateItems(s, "water_bottle", 1, s.Ground).Single();
        bottle.LiquidMl = 0;   // 只造起点：空瓶
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Piece(bottle)));
        Assert.That(E.BookmarkName(s, E.BookmarkAt(s, 1)!), Is.EqualTo("空水瓶"));
        Ok(E.DoInstant(s, InstantRequest.Pickup(bottle.InstanceId, 1)));
        Assert.That(E.BookmarkAt(s, 1)!.Ghost, Is.True, "起点：成了原位灰卡");
        Assert.That(E.BookmarkName(s, E.BookmarkAt(s, 1)!), Is.EqualTo("水瓶"));
    }

    /// <summary>
    /// B63b Q1064「灰卡只供查看位置」：灰卡不再指着那件实物——设签时那张卡（地面上的那把斧）的身份与灰卡不匹配；配对：拾起前匹配。
    /// </summary>
    [Test]
    public void Ghost_DoesNotMatchItsItem()
    {
        var s = Camp();
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        var onGround = BookmarkTarget.Piece(axe);
        Ok(E.SetBookmark(s, 2, onGround));
        Assert.That(GameEngine.BookmarkMatches(E.BookmarkAt(s, 2)!, onGround), Is.True, "配对：拾起前指着这把");
        Ok(E.DoInstant(s, InstantRequest.Pickup(axe.InstanceId, 1)));
        Assert.That(E.BookmarkAt(s, 2)!.Ghost, Is.True);
        Assert.That(GameEngine.BookmarkMatches(E.BookmarkAt(s, 2)!, onGround), Is.False);
    }

    /// <summary>对象名：柴炉读「柴炉」（S14 Q350 折叠柴炉卡名，CardStates.FireName）。</summary>
    [Test]
    public void Name_Stove()
    {
        var s = Camp();
        var fire = E.FiresIn(s, s.Ground).First();
        fire.Fac.StoveInstanceId = 999;   // 只造起点：这一座是柴炉（同 B66CookOneTests）
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Fire(fire.Id)));
        Assert.That(E.BookmarkName(s, E.BookmarkAt(s, 1)!), Is.EqualTo("柴炉"));
    }

    /// <summary>对象名：火堆已不在时读「火堆」（开发记录 B63b.4「对象已不在时用设签时的物品名」）；同区第二座野外火堆拆走后。</summary>
    [Test]
    public void Name_FireGone_Fallback()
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
        Assert.That(fires.Count, Is.EqualTo(2), "起点：两座");
        Ok(E.SetBookmark(s, 3, BookmarkTarget.Fire(fires[1].Id)));
        E.FacOf(s, s.Ground)!.ExtraFires.Clear();
        Assert.That(E.FindBookmark(s, 3).Find, Is.EqualTo(BookmarkFind.Lost), "起点：已不在");
        Assert.That(E.BookmarkName(s, E.BookmarkAt(s, 3)!), Is.EqualTo("火堆"));
    }

    /// <summary>
    /// 对象名：堆叠物读卡面标题——已鉴定普通白色活性物质单独成卡，标题「活性物质（白色·已鉴定）」（B22d Q178 A、配置 appraisal.identifiedName），不是物品名。
    /// </summary>
    [Test]
    public void Name_Stack_CardTitle()
    {
        var s = Camp();
        const string sub = "active_substance_white_unidentified";
        var item = E.CreateItems(s, sub, 1, s.Ground, false, new ItemSource { WorldEnemyId = 1, BattleId = 9, GrantEventId = "b63b-name" }).Single();
        item.Appraisal = new AppraisalRecord { InstanceId = item.InstanceId, Result = AppraisalRecord.OrdinaryNoEffect };   // 只造起点：已鉴定普通白色
        Assert.That(E.CardSideOf(item), Is.EqualTo(GameEngine.IdentifiedCardSuffix), "起点：已鉴定那一侧卡");
        Ok(E.SetBookmark(s, 1, StackTarget(E, item)));
        Assert.That(E.BookmarkName(s, E.BookmarkAt(s, 1)!), Is.EqualTo("活性物质（白色·已鉴定）"));
    }

    /// <summary>S14 D9「本局以真实活动地图身份保存」：整局复制（存档快照同此）带上书签，且是独立副本。</summary>
    [Test]
    public void Clone_KeepsBookmarks()
    {
        var s = Camp();
        var axe = E.CreateItems(s, "hatchet", 1, s.Ground).Single();
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Piece(axe)));
        var c = s.Clone();
        Assert.That(c.Bookmarks.Select(b => (b.Map, b.Slot, b.InstanceId)), Is.EqualTo(new[] { (s.Ground, 2, (int?)axe.InstanceId) }));
        c.Bookmarks[0].Slot = 9;
        Assert.That(s.Bookmarks[0].Slot, Is.EqualTo(2), "副本独立");
    }
}
