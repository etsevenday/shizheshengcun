using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B69b R363（S05 §D38、S04 文首 D38、S01 D38、S14 验收 D38-01／D38-02、02 Q1084 A）：采集／搜集／取水或清理安全结算后是否保留原对象。
/// 内核只判定（TakeSettleRetain），界面据此重新选中；不保留的情况按 D38-02：目标耗尽、上次水瓶已装满、自动暂停、进入战斗、主／子行动未结束；取消照原流程不保留。
/// </summary>
public class B69bSettleRetainTests : TestBase
{
    protected override bool NoEnemyApproach => true;

    private const string Berries = "berries";

    private GameState At(string node)
    {
        var s = New();
        E.DebugMapTeleport(s, node);
        if (s.Locations[node].Progress < 100) E.DebugSetProgress(s, node, 100);
        ReadDialogues(s);
        return s;
    }

    /// <summary>D38-01：一次采集完成，保留同一资源点；只用一次（再取为空），不自动开下一轮，下一轮仍要玩家自己开始。</summary>
    [Test]
    public void D38_01_Gather_Retains_Once_NoAutoNextRound()
    {
        var s = At("woods");
        s.Resources[Berries].Available = 6;
        Start(s, ActionRequest.Gather(Berries));
        Run(s);
        var w = E.TakeSettleRetain(s);
        Assert.That(w, Is.Not.Null);
        Assert.That((w!.Type, w.TargetId), Is.EqualTo((ActionType.Gather, Berries)));
        Assert.That(E.TakeSettleRetain(s), Is.Null, "读完即清，只用一次");
        Assert.That(s.Main, Is.Null, "不自动开下一轮");
        Assert.That(E.CanStart(s, ActionRequest.Gather(Berries)), Is.Null, "原入口照常可用，按当前库存重验");
    }

    /// <summary>D38-02 目标耗尽：采走最后一批（库存 2、每次 2）后不保留（对照见 D38_01）。</summary>
    [Test]
    public void D38_02_TargetExhausted_NotRetained()
    {
        var s = At("woods");
        s.Resources[Berries].Available = 2;
        Start(s, ActionRequest.Gather(Berries));
        Run(s);
        Assert.That(s.Resources[Berries].Available, Is.EqualTo(0));
        Assert.That(E.TakeSettleRetain(s), Is.Null);
    }

    /// <summary>取消照原流程，不保留；开始任何新行动也清掉上一次的结算（对照：D38_01 完成即保留）。</summary>
    [Test]
    public void D38_Cancel_And_NewAction_NotRetained()
    {
        var s = At("woods");
        s.Resources[Berries].Available = 6;
        Start(s, ActionRequest.Gather(Berries));
        Assert.That(E.Cancel(s).Ok, Is.True);
        Assert.That(E.TakeSettleRetain(s), Is.Null, "取消不保留");

        Start(s, ActionRequest.Gather(Berries));
        Run(s);
        Start(s, ActionRequest.Wait(30));
        Assert.That(E.Cancel(s).Ok, Is.True);
        Assert.That(s.Main, Is.Null);
        Assert.That(E.TakeSettleRetain(s), Is.Null, "其后开始过别的行动，不再保留上一次的对象");
    }

    /// <summary>D38-02 自动暂停：阈值提醒自动暂停时不保留；继续并正常完成后才保留。</summary>
    [Test]
    public void D38_02_AutoPause_NotRetained_UntilCompleted()
    {
        var s = At("woods");
        s.Resources[Berries].Available = 6;
        SetStats(s, 100, 80, 20.2, 90, 90, 60);
        Start(s, ActionRequest.Gather(Berries));
        Assert.That(Run(s, autoResume: false), Is.EqualTo(SegmentStatus.Paused), "起点：途中水分跌破提醒线自动暂停");
        Assert.That(E.TakeSettleRetain(s), Is.Null, "自动暂停（主行动未结束）不保留");
        E.Resume(s);
        Assert.That(Run(s, autoResume: false), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(E.TakeSettleRetain(s)?.TargetId, Is.EqualTo(Berries), "继续后正常完成才保留");
    }

    /// <summary>D38-02 进入战斗：结算后已在战斗里，不保留（对照：同样结算不开战时保留）。</summary>
    [Test]
    public void D38_02_Battle_NotRetained()
    {
        var s = At("woods");
        s.Resources[Berries].Available = 6;
        Start(s, ActionRequest.Gather(Berries));
        Run(s);
        Assert.That(s.LastSettled, Is.Not.Null, "起点：已成功结算");
        var foe = E.DebugSpawnEnemy(s, "shambler", "woods");
        Assert.That(E.DebugStartBattle(s, new[] { foe.Id }), Is.True, "起点：进入战斗");
        Assert.That(E.TakeSettleRetain(s), Is.Null);
    }

    /// <summary>
    /// 变异补测（SettleRetain.cs:20）：D38-02／Q1084 A「主／子行动未结束」不保留——只有主行动在办、只有子行动在办，各自都不保留
    /// （起点：成功结算后直接摆一个在办行动，模拟结算同一时刻另有行动未结束；对照：D38_01 两者都空时保留）。
    /// </summary>
    [Test]
    public void D38_02_MainOnly_Or_SubOnly_NotRetained()
    {
        var s = At("woods");
        s.Resources[Berries].Available = 6;
        Start(s, ActionRequest.Gather(Berries));
        Run(s);
        Assert.That(s.LastSettled, Is.Not.Null, "起点：已成功结算");
        s.Main = new ActionState { Type = ActionType.Wait, TargetId = "", Status = ActionStatus.Paused };
        Assert.That(s.Sub, Is.Null);
        Assert.That(E.TakeSettleRetain(s), Is.Null, "只有主行动未结束");

        var t = At("woods");
        t.Resources[Berries].Available = 6;
        Start(t, ActionRequest.Gather(Berries));
        Run(t);
        Assert.That(t.LastSettled, Is.Not.Null, "起点：已成功结算");
        t.Sub = new ActionState { Type = ActionType.Rest, TargetId = "", IsSub = true };
        Assert.That(t.Main, Is.Null);
        Assert.That(E.TakeSettleRetain(t), Is.Null, "只有子行动未结束");
    }

    /// <summary>离开结算时的地点（移动）不保留。</summary>
    [Test]
    public void D38_LeftPlace_NotRetained()
    {
        var s = At("woods");
        s.Resources[Berries].Available = 6;
        Start(s, ActionRequest.Gather(Berries));
        Run(s);
        Assert.That(s.LastSettled, Is.Not.Null, "起点：已成功结算");
        E.DebugMapTeleport(s, "field");
        Assert.That(E.TakeSettleRetain(s), Is.Null);
    }

    /// <summary>
    /// D38-02「上次水瓶已装满」：无限水源一次装满所选水壶后不保留；对照：随身容器被 30 公斤卡住只装了一部分（没装满）时保留同一水源。
    /// </summary>
    [Test]
    public void D38_02_ContainerFull_NotRetained_PartialRetained()
    {
        var s = At("stream");
        var jug = E.CreateItems(s, "ration_canteen", 1, s.Ground).Single();
        Start(s, ActionRequest.DrawWater("water", jug.InstanceId));
        Run(s);
        Assert.That(jug.LiquidMl, Is.EqualTo(2000), "起点：水壶装满");
        Assert.That(E.TakeSettleRetain(s), Is.Null, "上次水壶已装满，不保留");

        var t = At("stream");
        var jug2 = E.CreateItems(t, "ration_canteen", 1, ItemInstance.Carried).Single();
        // 起点：随身余量只剩 500—599 克（每 100 毫升脏水 100 克），本次只能装 500 毫升
        var left = Cfg.Carry.HardGrams - E.CarriedGrams(t) - 500;
        if (left / 500 > 0) E.CreateItems(t, "wood", left / 500, ItemInstance.Carried);
        if (left % 500 / 100 > 0) E.CreateItems(t, "cloth", left % 500 / 100, ItemInstance.Carried);
        Assert.That(Cfg.Carry.HardGrams - E.CarriedGrams(t), Is.InRange(500, 599), "起点：随身余量");
        Start(t, ActionRequest.DrawWater("water", jug2.InstanceId));
        Run(t);
        Assert.That(jug2.LiquidMl, Is.EqualTo(500), "起点：只装了 500 毫升，没装满");
        var w = E.TakeSettleRetain(t);
        Assert.That((w?.Type, w?.TargetId, w?.ContainerId), Is.EqualTo(((ActionType?)ActionType.Gather, "water", (int?)jug2.InstanceId)));
    }

    /// <summary>S04 D38：清理成功结束保留这块地的「清理」；次数用尽保持原真实禁用、不保留。</summary>
    [Test]
    public void D38_Clear_Retained_ExhaustedNot()
    {
        var s = At("woods");
        var (charges, _) = E.ClearChargesAt(s, "woods");
        Assert.That(charges, Is.GreaterThanOrEqualTo(2), "起点：至少 2 次清理");
        Start(s, ActionRequest.Clear());
        s.Main!.EncounterRoll = 1;   // 起点：本次不形成遭遇
        Run(s);
        var w = E.TakeSettleRetain(s);
        Assert.That((w?.Type, w?.TargetId), Is.EqualTo(((ActionType?)ActionType.Clear, "woods")));

        var t = At("woods");
        t.Locations["woods"].ClearCharges = 1;
        Start(t, ActionRequest.Clear());
        t.Main!.EncounterRoll = 1;
        Run(t);
        Assert.That(E.ClearChargesAt(t, "woods").charges, Is.EqualTo(0), "起点：次数用尽");
        Assert.That(E.TakeSettleRetain(t), Is.Null);
    }
}
