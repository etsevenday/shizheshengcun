using System.Reflection;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 开发计划 v0.9 批次 B22f：策划答复 Q179—Q207 里的小改与核对（策划提交 280f8be）。规则出处：各策划案「Q179—Q207 本节相关裁定」、
/// assets/20261103/party-combat-expedition-adjudications.json（PCE：shocks、checkpoint、xp、acceptance）、survival-adjudications.json、
/// 更新说明 2026-11-03「Q179-Q207」。Q180/Q181/Q183（招募身份、安全屋候补）、Q192（人口分层）、Q195（保护落空）、Q196（野外撤退来处）属 B22g/B22h，不在这里。
/// </summary>
public class B22fTests : BattleTestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static JObject Design(string name) => JObject.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name)));

    private GameState At(string node, int capacity, uint seed = 3001)
    {
        var s = New(seed);
        UnlockCapacity(s, capacity);
        s.GameMinute = At(2, 9, 0);
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugMapTeleport(s, node);
        return s;
    }

    /// <summary>把本场敌人逐个判死并结算胜利。</summary>
    private void WinBattle(GameState s)
    {
        var kill = typeof(GameEngine).GetMethod("KillEnemy", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var check = typeof(GameEngine).GetMethod("CheckVictory", BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var e in s.Battle!.Enemies.Where(e => e.Alive).ToList()) kill.Invoke(E, new object[] { s, e });
        check.Invoke(E, new object[] { s });
        Assert.That(s.Battle, Is.Null);
    }

    // ───────────── Q193 / Q187 m02 检查哨拦路战未胜禁探索、清理翻找、采集 ─────────────

    /// <summary>
    /// PLAN-Q193-01 / PLAN-Q193-02 / PLAN-Q187-01（m02 部分）：首次到达出现 1 只迟缓感染者固定战；未胜时探索、清理翻找、资源采集都不能开始，
    /// 原因写“先战胜检查哨拦路敌人”；可以沿已开边离开；撤退、重访、探索度 100 都不清除、不刷 HP；最终胜利才开营门并放开三项。
    /// </summary>
    [Test]
    public void PLAN_Q193_01_M02_BlocksExploreClearGather_UntilWin()
    {
        var s = At("m02_checkpoint", 1);
        Assert.That(E.FixedEnemiesAt(s, "m02_checkpoint").Select(w => w.EnemyId), Is.EqualTo(new[] { "z_slow" }));
        var z = Cfg.Enemies.Single(e => e.Id == "z_slow");
        Assert.That((z.Hp, z.Armor, z.Speed), Is.EqualTo((4.2, 0.0, 2.0)), "强度沿原 4.2HP/零甲/速度2");
        Assert.That(s.Battle, Is.Null, "到达不自动开战");
        s.Resources["m02_checkpoint_duty"].Discovered = true;
        foreach (var r in new[] { ActionRequest.Explore(), ActionRequest.Clear(), ActionRequest.Gather("m02_checkpoint_duty") })
            Assert.That(E.CanStart(s, r), Does.StartWith(GameEngine.CheckpointBlockText), r.Type.ToString());
        var back = E.EdgeBetween("m02_checkpoint", "m01_road")!;
        s.UnlockedEdges.Add(back.Id);
        s.Locations["m01_road"].Discovered = true;
        Assert.That(E.CanStart(s, ActionRequest.Travel("m01_road")), Is.Null, "可以沿已开边离开");

        // 交手后撤退：HP 保留、仍禁
        Ok(E.EngageFixed(s));
        s.Battle!.Enemies[0].Hp = 2.0;
        PlayerFirst(s);
        E.BattleStep(s);
        Force(s, Below(0.0001));
        Ok(Cmd(s, "retreat"));
        Assert.That(s.Battle, Is.Null);
        Assert.That(E.CanStart(s, ActionRequest.Explore()), Does.StartWith(GameEngine.CheckpointBlockText), "撤退不清除");
        // 重访：同一只、HP 不刷
        E.DebugMapTeleport(s, "m01_road");
        E.DebugMapTeleport(s, "m02_checkpoint");
        var left = E.FixedEnemiesAt(s, "m02_checkpoint");
        Assert.That(left, Has.Count.EqualTo(1), "不补第二只");
        Assert.That(left[0].Hp, Is.EqualTo(2.0).Within(1e-9), "重访不刷 HP");
        Assert.That(E.CanStart(s, ActionRequest.Clear()), Does.StartWith(GameEngine.CheckpointBlockText), "重访不清除");
        // 探索度 100 也不清除
        E.DebugSetProgress(s, "m02_checkpoint", 100);
        Assert.That(E.CanStart(s, ActionRequest.Clear()), Does.StartWith(GameEngine.CheckpointBlockText), "探索度 100 不清除");
        Assert.That(s.Progress.Flags, Does.Not.Contain("checkpoint_obstruction_cleared"));

        // 最终胜利（主角存活）：写清障事实、营门开、三项放开
        Ok(E.EngageFixed(s));
        WinBattle(s);
        Assert.That(s.Progress.Flags, Does.Contain("checkpoint_obstruction_cleared"));
        Assert.That(s.UnlockedEdges, Does.Contain("m02_checkpoint__h01_gate"));
        Assert.That(E.FixedBlockHere(s), Is.Null);
        Assert.That(E.CanStart(s, ActionRequest.Gather("m02_checkpoint_duty")) ?? "", Does.Not.StartWith(GameEngine.CheckpointBlockText));
        Assert.That(E.CanStart(s, ActionRequest.Clear()) ?? "", Does.Not.StartWith(GameEngine.CheckpointBlockText));
    }

    /// <summary>PLAN-Q193-02：旧档已有可信清障事实（checkpoint_obstruction_cleared）不反锁、不生成拦路战；已探索进度不回收。</summary>
    [Test]
    public void PLAN_Q193_02_OldClearedFact_NoRelock()
    {
        var s = New(3001);
        UnlockCapacity(s, 1);
        s.Progress.Flags.Add("checkpoint_obstruction_cleared");
        s.Locations["m02_checkpoint"].Progress = 50;
        E.DebugMapTeleport(s, "m02_checkpoint");
        Assert.That(E.FixedEnemiesAt(s, "m02_checkpoint"), Is.Empty, "不生成新拦路战");
        Assert.That(E.FixedBlockHere(s), Is.Null);
        Assert.That(E.CanStart(s, ActionRequest.Explore()), Is.Null);
        Assert.That(s.Locations["m02_checkpoint"].Progress, Is.EqualTo(50), "已探索不回收");
    }

    /// <summary>PCE checkpoint.oldSaves：新规则只限制未开始的探索/清理/采集；已在办的探索沿旧开工快照完成（各段推进不重验拦路战）。</summary>
    [Test]
    public void PLAN_Q193_02_InProgressExplore_FinishesBySnapshot()
    {
        var s = At("m02_checkpoint", 1);
        var st = E.FixedStateAt(s, "m02_checkpoint")!;
        // 模拟旧档：开工时还没有这条限制（这里临时记为已胜来开工），开工后拦路战照旧在
        st.Won = true;
        Start(s, ActionRequest.Explore());
        st.Won = false;
        Assert.That(E.FixedBlockHere(s), Is.Not.Null);
        Run(s);
        Assert.That(s.Locations["m02_checkpoint"].Progress, Is.GreaterThan(0), "已开工的探索照常完成");
        Assert.That(E.CanStart(s, ActionRequest.Explore()), Does.StartWith(GameEngine.CheckpointBlockText), "完成后新开工仍禁");
    }

    /// <summary>
    /// 开发假设 B22f-2（Q208 已选 A 确认，完整验收见 B22f2Tests TUT-Q208-01/02）：序章 route_onward 到检查哨、下一段未知且拦路战未胜时，下一步写“先战胜检查哨拦路敌人。”，不点亮探索入口；
    /// 胜利后回到 Q139 原句（探索句）。
    /// </summary>
    [Test]
    public void B22f_2_PrologueStep_AtM02_FightFirst()
    {
        var s = NewStory();
        ReadDialogues(s);
        E.DebugPrologue(s, "won");
        ReadDialogues(s);
        s.Progress.Flags.Add(GameEngine.FactCampRouteKnown);
        s.Progress.Flags.Add(GameEngine.FactVisitorMet);
        E.DebugMapTeleport(s, "m01_road");
        ReadDialogues(s);
        E.PrologueBoundary(s);
        ReadDialogues(s);
        Assert.That(s.Prologue.ObjectiveId, Is.EqualTo("route_onward"));
        E.DebugMapTeleport(s, "m02_checkpoint");
        ReadDialogues(s);
        E.PrologueBoundary(s);
        Assert.That(E.NextTravelSegment(s)!.Kind, Is.EqualTo(TravelSegmentKind.UnknownFixedBlocked));
        Assert.That(E.CurrentObjective(s)!.Step, Is.EqualTo("先战胜检查哨拦路敌人。"));
        Assert.That(E.ObjectiveFocus(s), Is.Null, "不点亮探索入口");
        E.DebugWinFixedHere(s);
        Assert.That(E.CurrentObjective(s)!.Step, Is.EqualTo("下一段路已开通，前往营门。"), "胜利后回到 Q139 原口径（清障揭出营门路线，已知可走）");
        Assert.That(E.ObjectiveFocus(s), Is.EqualTo("loc:h01_gate"));
    }

    // ───────────── Q179 首战教学样本单独成卡 ─────────────

    private const string Sub = "active_substance_white_unidentified";

    private ItemInstance Sample(GameState s, string owner, string grant, bool tutorial) =>
        E.CreateItems(s, Sub, 1, owner, false, new ItemSource { GrantEventId = grant, TutorialReward = tutorial }).Single();

    /// <summary>
    /// PLAN-Q179-01：地面与随身上教学样本单独成卡，标题“未鉴定的活性物质（首战教学）”，与普通样本（“未鉴定的活性物质”）、已鉴定普通样本
    /// （“活性物质（白色·已鉴定）”）各一张；底层 itemId、来源、交易保护不变；拖哪张卡只动那一侧；拾取到随身后仍单独一张。
    /// </summary>
    [Test]
    public void PLAN_Q179_01_TutorialSample_OwnCard_Ground_And_Carried()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == Sub);
        var g = s.Ground;
        var t = Sample(s, g, "tutorial-reward-b1", true);
        var o = Sample(s, g, "g-o", false);
        var a = Sample(s, g, "g-a", false);
        a.Appraisal = new AppraisalRecord { Result = AppraisalRecord.OrdinaryNoEffect, Minute = s.GameMinute };
        var plain = Cfg.Items.Single(i => i.Id == Sub).Name;
        Assert.That(E.FindItem(s, t.InstanceId)!.ItemId, Is.EqualTo(Sub), "底层 ID 不变");
        Assert.That((E.InstanceName(t), E.SubstanceLabel(t)), Is.EqualTo(("未鉴定的活性物质（首战教学）", "未鉴定的活性物质（首战教学）")));
        Assert.That(E.InstanceName(o), Is.EqualTo(plain));
        var cards = E.OrderedCards(s, g).Where(k => k.Split('|')[1] == Sub).ToList();
        Assert.That(cards, Is.EquivalentTo(new[] { $"{g}|{Sub}", $"{g}|{Sub}|{GameEngine.IdentifiedCardSuffix}", $"{g}|{Sub}|{GameEngine.TutorialCardSuffix}" }), "三张卡，标题不混");
        Assert.That(E.CardTitle(Sub, GameEngine.TutorialCardSuffix), Is.EqualTo("未鉴定的活性物质（首战教学）"));
        Assert.That(E.CardTitle(Sub, GameEngine.TutorialIdentifiedCardSuffix), Is.EqualTo("活性物质（白色·已鉴定·首战教学）"));
        Assert.That(E.CardTitle(Sub, null), Is.EqualTo(plain));
        // 拖教学卡只拿教学样本；拖普通卡只拿普通未鉴定那份（单实例选择不变）
        Assert.That(E.CardHead(s, DropSource.Parse($"card:{g}|{Sub}|{GameEngine.TutorialCardSuffix}")!)!.InstanceId, Is.EqualTo(t.InstanceId));
        Assert.That(E.CardHead(s, DropSource.Parse($"card:{g}|{Sub}")!)!.InstanceId, Is.EqualTo(o.InstanceId));
        // 交易保护不变
        Assert.That(typeof(GameEngine).GetMethod("TradeSampleBlocked", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(E, new object[] { s, t }), Is.EqualTo("教学样本不可交易"));
        // 拾取到随身：仍单独一张卡
        Ok(E.DoInstant(s, InstantRequest.Pickup(t.InstanceId, 1)));
        Ok(E.DoInstant(s, InstantRequest.Pickup(o.InstanceId, 1)));
        var carried = E.OrderedCards(s, ItemInstance.Carried).Where(k => k.Split('|')[1] == Sub).ToList();
        Assert.That(carried, Is.EquivalentTo(new[] { $"{ItemInstance.Carried}|{Sub}", $"{ItemInstance.Carried}|{Sub}|{GameEngine.TutorialCardSuffix}" }));
        Assert.That(E.FindItem(s, t.InstanceId)!.Source!.TutorialReward, Is.True, "来源不变");
    }

    /// <summary>
    /// PLAN-Q179-01（B22f2 起按 Q209 选 B）：教学样本带本实例鉴定记录（含看免费说明写的 fixed_tutorial_attack）用“活性物质（白色·已鉴定·首战教学）”并另成 tutapr 卡；
    /// 没有记录仍是未鉴定教学名。已鉴定教学不算普通已鉴定白色。详细验收见 B22f2Tests APP-Q209-01/02。
    /// </summary>
    [Test]
    public void PLAN_Q179_01_TutorialIdentifiedName_WithInstanceRecord()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == Sub);
        var t = Sample(s, ItemInstance.Carried, "tutorial-reward-b1", true);
        Assert.That((E.InstanceName(t), E.CardSideOf(t)), Is.EqualTo(("未鉴定的活性物质（首战教学）", GameEngine.TutorialCardSuffix)));
        Ok(E.AppraisalTutorialNote(s, t.InstanceId));
        var ti = E.FindItem(s, t.InstanceId)!;
        Assert.That(ti.Appraisal!.Result, Is.EqualTo(AppraisalRecord.FixedTutorialAttack));
        Assert.That((E.InstanceName(ti), E.CardSideOf(ti)), Is.EqualTo(("活性物质（白色·已鉴定·首战教学）", GameEngine.TutorialIdentifiedCardSuffix)));
        Assert.That(E.IsIdentifiedWhite(ti), Is.False, "教学样本不算普通已鉴定白色");
    }

    // ───────────── Q204 通关满 72 小时且内部无人才 RESET_READY ─────────────

    /// <summary>
    /// PLAN-Q204-01：通关满 72 世界小时、主队在父地点（内部无人）→ RESET_READY/“可重置”；主队在地牢里（含 01 缓冲，开发假设 B22f-4）或有进行中远征 →
    /// 仍 CLEARED/“已通关”，状态名与重置行注明冷却已到、需离开；不踢人、确认仍被原条件拦下；离开回父地点后才显示可重置并能确认。
    /// </summary>
    [Test]
    public void PLAN_Q204_01_ResetReadyOnlyWhenEmpty()
    {
        var s = B21EntryTests.AtCrypt(E, 2241);
        UnlockCapacity(s, 3);
        E.DebugTeleport(s, "d01_08");
        E.DebugSetProgress(s, "d01_08", 100);
        E.DebugInstanceFact(s, "d01", "guardianDefeated");
        Start(s, ActionRequest.Gather("d01_08_unique"));
        Run(s);
        Assert.That(E.DungeonCleared(s, "d01"), Is.True);
        // 还在核心房（内部，远征进行中）
        var inst = s.DungeonInstances["d01"];
        Assert.That(inst.ClearedAt, Is.Not.Null);
        s.GameMinute = inst.ResetEligibleAt!.Value;
        var parent = E.DungeonCfg("d01")!.Parent;

        // 在 01 缓冲（内部）：冷却已到但不标可重置
        E.DebugTeleport(s, "d01_01");
        Assert.That((E.DungeonCooldownDone(s, "d01"), E.DungeonOccupied(s, "d01"), E.DungeonResetReady(s, "d01")), Is.EqualTo((true, true, false)));
        Assert.That(E.DungeonStatus(s, "d01"), Is.EqualTo(DungeonStatuses.Cleared));
        Assert.That(E.DungeonStatusLabel(s, "d01"), Is.EqualTo("已通关（冷却已到，离开地牢后才可重置）"));
        Assert.That(E.ExpeditionPreview(s, "d01").StatusName, Does.Contain("冷却已到"));
        Assert.That(E.ResetStatusText(s, "d01"), Does.Contain("冷却已到，但地牢里还有人"));
        Assert.That(E.ResetDungeon(s, "d01").Ok, Is.False);
        Assert.That(s.CurrentLocation, Is.EqualTo("d01_01"), "不强踢");

        // 回父地点（内部无人）：可重置，确认条件照原规则全满足才可确认
        E.DebugTeleport(s, parent);
        Assert.That(s.Expedition, Is.Null);
        Assert.That(E.DungeonResetReady(s, "d01"), Is.True);
        Assert.That(E.DungeonStatus(s, "d01"), Is.EqualTo(DungeonStatuses.ResetReady));
        Assert.That(E.DungeonStatusLabel(s, "d01"), Is.EqualTo("可重置"));
        Assert.That(E.ResetStatusText(s, "d01"), Does.Contain("已可重置"));
        Assert.That(E.ResetConditions(s, "d01").Select(c => c.Text).ToList(), Has.Count.EqualTo(6), "确认条件条目不变");
        Assert.That(E.ResetBlocked(s, "d01"), Is.Null);
        Ok(E.ResetDungeon(s, "d01"));
        Assert.That(s.DungeonInstances["d01"].Generation, Is.EqualTo(2));
    }

    // ───────────── Q202 远征显示（交开发方定） ─────────────

    /// <summary>PLAN-Q202-01 ②：地牢实例没有进行中的远征时状态写“未开始远征”（进行中实例注“未通关”）；远征进行中仍“进行中（未通关）”。</summary>
    [Test]
    public void PLAN_Q202_01_NoExpedition_StatusText()
    {
        var s = B21EntryTests.AtBuffer(E, 2301);
        Assert.That(s.Expedition, Is.Null);
        Assert.That(E.DungeonStatusLabel(s, "d01"), Is.EqualTo("未开始远征"), "到了 01、还没确认开始");
        Start(s, ActionRequest.Travel("d01_02", true));
        Run(s);
        Assert.That(s.Expedition?.DungeonId, Is.EqualTo("d01"));
        Assert.That(E.DungeonStatusLabel(s, "d01"), Is.EqualTo("进行中（未通关）"));
        Assert.That(E.ExpeditionPreview(s, "d01").StatusName, Is.EqualTo("进行中（未通关）"));
        // 远征结束（开发传送离开）后实例仍 ACTIVE，但没有进行中的远征
        E.DebugTeleport(s, E.DungeonCfg("d01")!.Parent);
        Assert.That(s.Expedition, Is.Null);
        Assert.That(E.DungeonStatus(s, "d01"), Is.EqualTo(DungeonStatuses.Active), "规则状态不变（只改显示）");
        Assert.That(E.DungeonStatusLabel(s, "d01"), Is.EqualTo("未开始远征（未通关）"));
        Assert.That(E.ExpeditionPreview(s, "d01").StatusName, Is.EqualTo("未开始远征（未通关）"));
    }

    /// <summary>PLAN-Q202-01 ③：惊魂未定截止前，接敌前的受惊预估注明“惊魂未定：恐慌+10（只下一场）”；只读不消费，过期后不再写。</summary>
    [Test]
    public void PLAN_Q202_01_FearNote_MentionsShaken()
    {
        var s = New(3101);
        UnlockCapacity(s, 1);
        var w = E.DebugSpawnEnemy(s, "shambler", s.CurrentLocation);
        var group = E.VisibleEnemiesAt(s, s.CurrentLocation);
        Assert.That(E.FearNote(s, group, GameEngine.FearApproach), Does.Not.Contain("惊魂未定"));
        s.Player.ShakenUntil = s.GameMinute + 60;
        Assert.That(E.FearNote(s, group, GameEngine.FearApproach), Does.EndWith("；惊魂未定：恐慌+10（只下一场）"));
        Assert.That(s.Player.ShakenUntil, Is.EqualTo(s.GameMinute + 60), "只读，不消费");
        s.GameMinute += 61;
        Assert.That(E.FearNote(s, group, GameEngine.FearApproach), Does.Not.Contain("惊魂未定"), "到期不再写");
    }

    // ───────────── Q207 净化也计烹饪每日 30（净化子限 4） ─────────────

    private static string Key(GameState s, string kind) => $"{Clock.Day(s.GameMinute)}|{kind}|cooking";

    private static int Get(GameState s, string kind) => s.Player.DailyCounts.TryGetValue(Key(s, kind), out var n) ? n : 0;

    /// <summary>
    /// 营地、学会全部知识；清掉水与净水片后放一批脏水与 n 片净水片。
    /// B61a2b（S10 B61a Q1053 撤水卡）：一批 2,000 毫升脏水由 20 份脏水卡改为当前地面一只装满脏水的分量水壶。
    /// </summary>
    private GameState WaterCamp(int tablets = 1)
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        s.Items.RemoveAll(i => i.ItemId is "dirty_water" or "clean_water" or "purification_tablet");
        WaterCanteen(s);
        E.CreateItems(s, "purification_tablet", tablets, s.CurrentLocation);
        return s;
    }

    /// <summary>B61a2b（S10 B61a2 Q1136 A）：对一只整 2,000 毫升脏水的容器放净水片（0 分钟），再等 20 分钟（原制作行动 ex_tablet_water）。</summary>
    private void Purify(GameState s)
    {
        var row = E.TabletCandidates(s).First(r => r.Ml == 2000);
        UseTablet(s, s.Items.Single(i => i.InstanceId == row.InstanceId));
        PassMinutes(s, 20);
    }

    /// <summary>B61a2b：净水片经验预估句（原 Preview(Craft(ex_tablet_water)).XpGains 的同一 FixedWaitWaterXpPreview）。</summary>
    private string[] TabletXp(GameState s) => new[] { E.FixedWaitWaterXpPreview(s, Cfg.Recipes.Single(r => r.Id == "ex_tablet_water"), 1) };

    [Test, Category("DesignSync")]
    public void PLAN_Q207_Contract_TotalAndSubcap()
    {
        var x = Design("design.pce.json")["xp"]!;
        Assert.That(((int)x["totalDailyCookingCap"]!, (int)x["purificationDailySubcap"]!),
            Is.EqualTo((Cfg.Progression.Cooking.FoodDailyCap, Cfg.Progression.Cooking.WaterDailyCap)));
        Assert.That((Cfg.Progression.Cooking.FoodDailyCap, Cfg.Progression.Cooking.WaterDailyCap), Is.EqualTo((30, 4)));
    }

    /// <summary>PLAN-Q207-02 例一：当天食品已得 28，净水片净化应得 4 只给 2（总 30、净化 2）；随后净化/食品均 0。</summary>
    [Test]
    public void PLAN_Q207_02_Food28_ThenPurify_Gives2()
    {
        var s = WaterCamp(2);
        s.Player.DailyCounts[Key(s, GameEngine.DailyXp)] = 28;
        // B61a2b（Q1136 A）：预估改读净水片经验句、放片后等 20 分钟；完成句改读设施完成日志；再一批改为再放一只满脏水的水壶。
        Assert.That(TabletXp(s), Has.Some.Contains("烹饪经验+2").And.Some.Contains("今日只剩2"));
        var cook0 = s.Skills["cooking"].Xp;
        Purify(s);
        Assert.That(s.Skills["cooking"].Xp - cook0, Is.EqualTo(2));
        Assert.That((Get(s, GameEngine.DailyXp), Get(s, GameEngine.DailyWaterXp)), Is.EqualTo((28, 2)), "总 30、净化 2");
        Assert.That(s.Log.Last(l => l.Kind == "FacilityDone").Text, Does.Contain("烹饪经验+2（烹饪每日总上限30，只剩2）"));
        // 再一批：净化子限还剩 2，但总额已满 → 0
        WaterCanteen(s);
        Assert.That(TabletXp(s), Has.Some.Contains("今日烹饪经验已满30（含净化）"));
        Purify(s);
        Assert.That(s.Skills["cooking"].Xp - cook0, Is.EqualTo(2));
        Assert.That(s.Log.Last(l => l.Kind == "FacilityDone").Text, Does.Contain("今日烹饪经验已满30（含净化）"));
    }

    /// <summary>PLAN-Q207-02 例二：先净化 4，食品最多再 26（直烤肉 per 3 时 30 → 只剩 26 时第 9 份只给 2）。</summary>
    [Test]
    public void PLAN_Q207_02_Purify4_ThenFoodAtMost26()
    {
        var s = New();
        s.Player.DailyCounts[Key(s, GameEngine.DailyWaterXp)] = 4;
        s.Player.DailyCounts[Key(s, GameEngine.DailyXp)] = 24;   // 食品已 24：总 28，食品只剩 2（若不计净化会剩 6）
        var cookXp = typeof(GameEngine).GetMethod("CookFoodRoom", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var day = Clock.Day(s.GameMinute);
        Assert.That((int)cookXp.Invoke(E, new object[] { s.Player, day, 3 })!, Is.EqualTo(2), "30 − 4 − 24 = 2");
        s.Player.DailyCounts[Key(s, GameEngine.DailyXp)] = 0;
        Assert.That((int)cookXp.Invoke(E, new object[] { s.Player, day, 40 })!, Is.EqualTo(26), "先净化 4，食品最多 26");
        Assert.That(E.CookActiveXpPreview(s, 40), Does.Contain("烹饪经验+26").And.Contain("今日只剩26"));
    }

    /// <summary>
    /// PLAN-Q207-02 例三与旧档：旧档当天已得食品 30 + 净化 4 = 34 不倒扣，当天新增 0；完成日（次日）新额正常。
    /// 主动烹饪配方（远征口粮棒等 xpSkill=cooking）也走同一总额。
    /// </summary>
    [Test]
    public void PLAN_Q207_02_OldSave34_NoClawback_NextDayFresh()
    {
        var s = WaterCamp(1);
        s.Player.DailyCounts[Key(s, GameEngine.DailyXp)] = 30;
        s.Player.DailyCounts[Key(s, GameEngine.DailyWaterXp)] = 4;
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        var cook0 = t.Skills["cooking"].Xp;
        Assert.That((Get(t, GameEngine.DailyXp), Get(t, GameEngine.DailyWaterXp)), Is.EqualTo((30, 4)), "不倒扣、不迁移");
        Assert.That(E.CookActiveXpPreview(t, 5), Does.Contain("今日烹饪经验已满30（含净化）"));
        // 食品已 30、净化 0 的情形：净化也给 0
        t.Player.DailyCounts[Key(t, GameEngine.DailyWaterXp)] = 0;
        // B61a2b（Q1136 A）：净水片改为放片后等 20 分钟；次日那批的 20 份脏水卡改为再放一只满脏水的水壶。
        Assert.That(TabletXp(t), Has.Some.Contains("今日烹饪经验已满30（含净化）"));
        Purify(t);
        Assert.That(t.Skills["cooking"].Xp, Is.EqualTo(cook0), "当天新增 0");
        // 次日 00:00 后完成：按完成日新额
        t.GameMinute = At(Clock.Day(t.GameMinute) + 1, 0, 30);
        WaterCanteen(t);
        E.CreateItems(t, "purification_tablet", 1, t.CurrentLocation);
        Purify(t);
        Assert.That(t.Skills["cooking"].Xp - cook0, Is.EqualTo(4), "完成日新额正常");
    }

    /// <summary>PLAN-Q207-01：锅烧水净化也受总额 30：当天食品已 29，锅净化 1000ml 应得 2 只给 1。</summary>
    [Test]
    public void PLAN_Q207_01_PotWater_AlsoCountsTotal()
    {
        var s = New();
        s.Player.DailyCounts[Key(s, GameEngine.DailyXp)] = 29;
        var pot = First(s, "pot");
        E.DebugGive(s, "dirty_water", 10, "camp");   // B56：每份100毫升，×5 保持原 1000 毫升
        Ok(E.DoInstant(s, InstantRequest.FillPot(First(s, "dirty_water", "camp").InstanceId, pot.InstanceId, 10)));
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true; fac.FuelMinutes = 240;
        Assert.That(E.CookXpLine(s, pot), Does.Contain("也计烹饪每日总上限30").And.Contain("今日只剩1"));
        var cook0 = s.Skills["cooking"].Xp;
        Start(s, ActionRequest.Wait(30));
        Run(s);
        Assert.That(s.Skills["cooking"].Xp - cook0, Is.EqualTo(1), "min(2, 4−0, 30−29)=1");
        Assert.That((Get(s, GameEngine.DailyXp), Get(s, GameEngine.DailyWaterXp)), Is.EqualTo((29, 1)));
    }
}
