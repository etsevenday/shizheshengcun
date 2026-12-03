using Bunit;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B58「物品保质显示改新鲜度百分比」网页壳（S06／S14「2026-11-18 B53b试玩原批」§Q1000、「2026-11-19 B58新鲜度原批」§Q1021／Q1023／Q1024／Q1025／Q1026；
/// 02 Q1000、Q1021、Q1023—Q1026 策划答复；合同 assets/20261119/b58-q1020-q1027-freshness-display.json）：
/// 真正渲染随身卡行（ItemShelf）、物品详情（ItemDetail）、晾制架（DryingOverlay）、队伍面板认领箱（PartyPanel），断玩家看到的文字。
/// 百分比期望按「剩余 ÷ 完整保鲜时长，向下取整」写字面量（野果完整 1440 分钟，data/config.v0.6.json）；起点用 CreateItems 造，时间只经等待推进。
/// </summary>
public class B58FreshnessUiTests : WebTestBase
{
    private static JObject B58 => JObject.Parse(File.ReadAllText(ContractPath()));

    private static string ContractPath()
    {
        var dir = new DirectoryInfo(NUnit.Framework.TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "doc", "策划案"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null, "找不到仓库根目录");
        var hits = Directory.GetFiles(Path.Combine(dir!.FullName, "doc", "策划案"), "b58-q1020-q1027-freshness-display.json", SearchOption.AllDirectories);
        Assert.That(hits, Has.Length.EqualTo(1));
        return hits[0];
    }

    /// <summary>空闲等待推进到指定分钟（按 5 分钟段），多余的等待在边界取消。</summary>
    private void AdvanceTo(int minute)
    {
        while (S.GameMinute < minute)
        {
            if (S.Main == null) Assert.That(E.Start(S, ActionRequest.Wait(30)).Ok, Is.True);
            E.Advance(S);
        }
        if (S.Main?.Type == ActionType.Wait) E.Cancel(S);
        G.Notify();
    }

    /// <summary>
    /// B53B-Q1000-01／02（S06 Q1000「物品卡…沿这套口径」、Q1026「无保质机制的物品省去新鲜度和“不会腐败／不腐败”的同类行」）：
    /// 随身野果卡第二行开局「新鲜度100%」，推进 360 分钟后「新鲜度75%」（1080/1440），不出「小时后腐败」；木材卡没有第二行（不写「不会腐败」）。
    /// </summary>
    [Test]
    public void Q1000_CarriedCard_Line2Percent_NonPerishableNoLine()
    {
        S.Items.RemoveAll(i => i.IsCarried && i.ItemId is "berry" or "wood");
        var t0 = S.GameMinute;
        E.CreateItems(S, "berry", 3, ItemInstance.Carried);
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        G.Notify();
        var cut = Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, ItemInstance.Carried));
        Assert.That(cut.Find("[data-pt=card-berry] .k2-l2").TextContent, Is.EqualTo("新鲜度100%"));
        Assert.That(cut.FindAll("[data-pt=card-wood] .k2-l2"), Is.Empty, "无保质机制不出第二行");
        Assert.That(cut.Find("[data-pt=card-wood]").GetAttribute("data-tip"), Does.Not.Contain("腐败"));

        AdvanceTo(t0 + 360);
        cut.Render();
        Assert.That(cut.Find("[data-pt=card-berry] .k2-l2").TextContent, Is.EqualTo("新鲜度75%"));
        Assert.That(cut.Markup, Does.Not.Contain("后腐败"));
    }

    /// <summary>
    /// B58-Q1023-01（S06／S14 Q1023「物品详情、装备速览等原静态保质时长行去掉固定时长，已有实际批次时显示当前实际新鲜度」）：
    /// 选中随身野果，详情首屏「批次」行写「×3 · 新鲜度75%」，没有「保质期 N小时」行；配对：推进前同一行是「新鲜度100%」。
    /// </summary>
    [Test]
    public void Q1023_ItemDetail_BatchLinePercent_NoStaticShelfRow()
    {
        S.Items.RemoveAll(i => i.ItemId == "berry");
        var t0 = S.GameMinute;
        E.CreateItems(S, "berry", 3, ItemInstance.Carried);
        G.Select(new Selection { Kind = SelectionKind.ItemGroup, Id = "berry", Owner = ItemInstance.Carried });
        var cut = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut.Markup, Does.Contain("×3 · 新鲜度100%"));
        AdvanceTo(t0 + 360);
        cut.Render();
        Assert.That(cut.Markup, Does.Contain("×3 · 新鲜度75%"));
        // 原静态行在「说明」组里，默认收起；展开后再断（起点：组体确实渲染出来）
        if (!cut.Find($"[data-fold={RailGroups.Desc}]").ClassList.Contains("open")) cut.Find($"[data-fold={RailGroups.Desc}] .rail-fold-head").Click();
        Assert.That(cut.FindAll($"[data-fold={RailGroups.Desc}] .rail-fold-body"), Has.Count.EqualTo(1));
        Assert.That(cut.Markup, Does.Not.Contain("保质期").And.Not.Contain("24小时").And.Not.Contain("后腐败"));
    }

    /// <summary>
    /// B58-Q1026-01（S06／S14 Q1026：无保质机制的物品省去新鲜度和“不会腐败／不腐败”的同类行）：随身木材分两批（一批带发放来源，真实批次不同），
    /// 详情「批次」组逐批列出两行，都不写「不会腐败」。配对：有期限的野果批次行写「新鲜度100%」（上一条）。
    /// </summary>
    [Test]
    public void Q1026_ItemDetail_NonPerishableBatches_NoNeverSpoilsLine()
    {
        S.Items.RemoveAll(i => i.ItemId == "wood");
        var w = E.CreateItems(S, "wood", 3, ItemInstance.Carried).Single();
        var other = E.SplitOff(S, w, 1);
        other.Source = new ItemSource { GrantEventId = "b58-test" };   // 起点：来源不同 → 另一真实批次
        G.Select(new Selection { Kind = SelectionKind.ItemGroup, Id = "wood", Owner = ItemInstance.Carried });
        var cut = Ctx.RenderComponent<ItemDetail>();
        var head = cut.Find($"[data-fold={RailGroups.Batch}] .rail-fold-head");
        if (!cut.Find($"[data-fold={RailGroups.Batch}]").ClassList.Contains("open")) head.Click();
        Assert.That(cut.FindAll(".batch.readonly"), Has.Count.EqualTo(2), "起点：两批逐行");
        Assert.That(cut.Markup, Does.Not.Contain("不会腐败").And.Not.Contain("新鲜度"));
    }

    /// <summary>
    /// B58-Q1023-01（晾制成品预估写合同 snippets.newOutputPreview）＋ B58-Q1025-01（晾制架面板 ⓘ 不再附通用保质说明「晾制时原料暂停保质；成品正常计时。」）：
    /// 果干一行写「→ 果干×1（完成时新鲜度100%）」，不写「完成起保质」；面板副标题悬停只剩被动工作信息。
    /// </summary>
    [Test]
    public void Q1023_Q1025_DryingOverlay_OutputPreview_NoGeneralShelfTip()
    {
        E.DebugBuildAllWorkshops(S);
        S.Skills["cooking"].Level = 5;
        var cut = Ctx.RenderComponent<DryingOverlay>();
        var row = cut.Find("[data-dry-recipe=dry_berries]").TextContent;
        Assert.That(row, Does.Contain(B58["snippets"]!["newOutputPreview"]!.ToString()).And.Not.Contain("完成起保质"));
        var tips = cut.FindAll(".sub-head .sub").Select(x => x.GetAttribute("title")).ToList();
        Assert.That(tips, Is.EqualTo(new[] { GameEngine.DryingPassiveText }));
        Assert.That(cut.Markup, Does.Not.Contain(GameEngine.DryingShelfHelpText));
    }

    /// <summary>
    /// B58-Q1021-01（网页壳）：晾制位里冻结的野果（剩 720/1440＝50%）展开后卡片状态只写「新鲜度50%」，推进 60 分钟仍是 50%，不出「暂停」字样。
    /// </summary>
    [Test]
    public void Q1021_DryingSlotCards_FrozenPercentOnly()
    {
        E.DebugBuildAllWorkshops(S);
        S.Skills["cooking"].Level = 5;
        S.Items.RemoveAll(i => i.ItemId is "berry" or "dried_berries");
        var t0 = S.GameMinute;
        foreach (var b in E.CreateItems(S, "berry", 2, ItemInstance.Carried)) b.ExpiresAt = t0 + 720;
        Assert.That(E.StartDrying(S, "dry_berries").Ok, Is.True);
        AdvanceTo(t0 + 60);
        var cut = Ctx.RenderComponent<DryingOverlay>();
        cut.Find("[data-pt=dry-toggle][data-slot='0']").Click();
        var cards = cut.FindAll("[data-dry-items='0'] [data-pt=fac-item] .ir-status").Select(x => x.TextContent).ToList();
        Assert.That(cards, Is.EqualTo(new[] { "新鲜度50%", "新鲜度50%" }));
        Assert.That(cut.Markup, Does.Not.Contain("保质暂停").And.Not.Contain("保质到"));
    }

    /// <summary>
    /// B58-Q1024-01／B58-Q1025-01（系统说明「保质与腐败」）：写新鲜度、去掉固定保质小时（原「卡上写“N小时后腐败”」「例如水煮肉24小时」）；
    /// 原散在操作界面的通用保质规则（「加工时原料暂停保质。」「保质照常」「保质不变」「最早到期在前」，02 Q1025 列举）保留原用词、集中在本分类；
    /// 卡上不再写「受热保护中」（Q1039）。配对：操作界面不再附（内核 B51aTests.Q724_A01／Q722、本类认领箱测试）。
    /// </summary>
    [Test]
    public void Q1024_Q1025_HelpSpoilEntry_PercentNoHours_GeneralRulesCollected()
    {
        var spoil = HelpCatalog.Entry("items", "spoil")!.Paragraphs(E, S).ToList();
        Assert.That(spoil, Has.Some.Contains("新鲜度75%").And.Some.Contains("100%"));
        Assert.That(spoil, Has.None.Contains("小时后腐败").And.None.Contains("24小时").And.None.Contains("受热保护中"));
        Assert.That(spoil, Has.Some.Contains("加工时原料暂停保质。"));
        Assert.That(string.Join("", spoil), Does.Contain("保质照常").And.Contain("保质不变").And.Contain("最早到期在前").And.Contain(GameEngine.DryingShelfHelpText));
    }

    /// <summary>
    /// B58-Q1025-01（操作区只露出当前信息）：队伍面板的收容所认领箱与旧实例遗物认领箱行写「只能在这里取」，不再附通用规则「保质照常」；
    /// 箱里物品仍在（本测试的起点物）。配对：系统说明里有「保质照常」（上一条）。
    /// </summary>
    [Test]
    public void Q1025_PartyPanelBoxes_NoGeneralShelfClause()
    {
        S.Remains["claim_t"] = new RemainsState { Name = "林昭", LocationId = S.CurrentLocation, Minute = S.GameMinute, Cause = "退役", Kind = RemainsState.ClaimKind };
        S.Remains["relic_t"] = new RemainsState { Name = "旧实例遗物认领箱", LocationId = S.CurrentLocation, Minute = S.GameMinute, Cause = "副本重置", Kind = RemainsState.RelicKind };
        E.CreateItems(S, "berry", 1, ItemInstance.RemainsOwner("claim_t"));
        E.CreateItems(S, "berry", 1, ItemInstance.RemainsOwner("relic_t"));
        G.ToggleBoxes();
        G.Notify();
        var cut = Ctx.RenderComponent<PartyPanel>();
        var claim = cut.Find("[data-remains=claim_t]").TextContent;
        var relic = cut.Find("[data-remains=relic_t]").TextContent;
        Assert.That(claim, Does.Contain("只能在这里取").And.Not.Contain("保质照常"));
        Assert.That(relic, Does.Contain("只能在这里取").And.Not.Contain("保质照常"));
    }
}
