namespace Survival.Core.Tests;

/// <summary>
/// B68 界面接线（S14 Q1045「战斗、对白及城内服务页本批不新增方形问号」，验收 Q1045-02）：测试工程不引用网页壳，这里读组件源码确认
/// 战斗画面、对白层、城内服务页没有挂方形角标组件；配对：表内功能页确实挂了同一组件（行为与所指条目由 bUnit B68HelpBadgeUiTests 测）。
/// </summary>
public class B68UiWiringTests
{
    private static string Web(string relative) => SourceText.Web(relative);

    private const string Badge = "<HelpBadge";

    /// <summary>Q1045-02：战斗（全屏战斗画面、操作台、战斗物资／装备查看）、对白（对白层、对话记录）、城内服务页不挂角标。</summary>
    [Test]
    public void Q1045_02_BattleDialogueCityService_NoBadge()
    {
        var none = new[]
        {
            "Components/BattleScreen.razor", "Components/BattlePanel.razor", "Components/BattleSupplies.razor", "Components/BattleEquip.razor",
            "Components/DialogueLayer.razor", "Components/DialogueLines.razor", "Components/DialogueLogOverlay.razor",
            "Components/CityServiceOverlay.razor",
        };
        Assert.That(none, Has.Length.EqualTo(8));
        foreach (var f in none) Assert.That(Web(f), Does.Not.Contain(Badge), f);
    }

    /// <summary>配对：Q1045 表内的功能页都挂了角标组件（地图、制作／工地／陶窑工作区、火堆与锅、晾制架、投料盘、容器详情、食饮盘、属性、状态、休息）。</summary>
    [Test]
    public void Q1045_TablePages_HaveBadge()
    {
        var pages = new[]
        {
            "Components/MapOverlay.razor", "Components/CraftOverlay.razor", "Components/FireMenu.razor", "Components/DryingOverlay.razor",
            "Components/ActionPops.razor", "Components/ItemDetail.razor", "Components/FeedPop.razor", "Components/AttrDetail.razor",
            "Components/StatusPop.razor", "Components/RestOverlay.razor",
        };
        Assert.That(pages, Has.Length.EqualTo(10));
        foreach (var f in pages) Assert.That(Web(f), Does.Contain(Badge), f);
    }
}
