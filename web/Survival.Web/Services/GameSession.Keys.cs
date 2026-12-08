using Survival.Core.Engine;

namespace Survival.Web.Services;

/// <summary>这一下 Esc 由谁承接（B43，S14 2026-11-12「返回 ESC／取消 ESC：哪个真实控件承接当前Esc层级，就在哪个控件显示」）。</summary>
public enum EscOwner
{
    /// <summary>没有游戏局（标题页等）。</summary>
    None,
    /// <summary>没有可收的子层：Esc 打开当前情境的菜单（顶栏或战斗区的「菜单 ESC」）。</summary>
    OpenMenu,
    /// <summary>游戏菜单／结算菜单开着：底部「继续游戏／返回结算」收起菜单。</summary>
    Menu,
    /// <summary>战斗层菜单开着：底部「返回战斗／继续游戏」收起菜单。</summary>
    BattleMenu,
    /// <summary>死亡结算页的「查看记录」层。</summary>
    DeathLog,
    DropQty,
    /// <summary>B64b2（S07 D14）：拖放「选择操作」层：「取消」关闭回原来源卡。</summary>
    DropChoice,
    /// <summary>B65a（S07 D12）：卡下「用于…」选择层（含用药预估页）：「取消」关闭回原卡下操作窗，不执行。</summary>
    UseFor,
    /// <summary>B57b 试玩修复 2：工地页「投入材料」数量窗（「取消」），只收数量窗、工地页留着。</summary>
    SiteQty,
    Status,
    /// <summary>居中局部盘（就近盘、点火、食饮、选卡盘）：盘里的「取消」。</summary>
    Disk,
    Pop,
    /// <summary>B35c：地图（普通层与城市层）有所选目的地时，Esc 先取消选择（沿原鸟瞰“先收固定说明再关”），下一次才关地图。查来源定位时不在此层。</summary>
    MapPick,
    Ignite,
    Feed,
    /// <summary>整备交接盘或比较／来源工作区：「返回」。</summary>
    GearSub,
    /// <summary>B63b（S14 D9）：右栏「设为书签」的数字层（只收数字层，卡与详情留着）。</summary>
    BookmarkPick,
    /// <summary>面板开着时选中卡的操作（先清选中）。</summary>
    PanelSelection,
    /// <summary>BM4a（Q554）：成长页练习盘开着——盘内「返回」承接（只收盘、丢草稿），下一次 ESC 才关成长页。</summary>
    PracticeBack,
    /// <summary>B45：火堆加工菜单的内容层／加工位层「返回」（退回父层，主层才由 Panel 关闭）。</summary>
    FacBack,
    /// <summary>系统说明内退一级：「‹ 返回」（目录层时等于关闭）。</summary>
    HelpBack,
    /// <summary>一级面板本身：「关闭／取消／返回」。</summary>
    Panel,
    /// <summary>右栏人物二级页：「‹ 人物」。</summary>
    CharPage,
    /// <summary>B53a：右栏丢弃子区——确认层「返回」退回数量／主层，数量层「返回」退回主层，主层「取消」收起（都不删除）。</summary>
    Discard,
    Selection,
    FeedTail,
    /// <summary>B34 试玩修复 B2：战斗自然收束后仍开着的只读「战斗记录」页（「返回当前画面」）。</summary>
    EndedLog,
    // 全屏战斗（BattleEscape 的顺序）
    MedTray,
    BattleHelp,
    BattleDrawer,
    /// <summary>B47b（R03 §Q619）：技能卡的锁级说明浮层（键盘停留或悬停显示中）。</summary>
    LockNote,
    /// <summary>B47b（R03 §Q619）：「调整站位」选号位草稿。</summary>
    SwapDraft,
    /// <summary>B34a：全屏战斗操作台下方展开的「战斗信息／战报」阅读区（Q570）。</summary>
    BattleInfo,
    BattleAction,
    BattleView,
}

public sealed partial class GameSession
{
    private bool ShelfSelectionKind => Selected.Kind is SelectionKind.ItemGroup or SelectionKind.Tool or SelectionKind.PotLiquid;

    /// <summary>
    /// B43：当前这一下 Esc 由哪一层承接——与 GameScreen.Escape 实际执行的顺序同源（常态 <see cref="NormalEscOwner"/>、
    /// 全屏战斗 <see cref="BattleEscape"/> 的顺序；B41e3 起没有“敌踪选择”层），供界面只在承接本次 Esc 的那个控件上显示「ESC」键帽。
    /// 对白锁时 Esc 不收背后子层、直接开菜单（Q322）；反馈窗由窗口自己处理，不在这里。
    /// </summary>
    public EscOwner EscOwner
    {
        get
        {
            if (State == null) return EscOwner.None;
            if (S.Progress.Dead) return MenuOpen ? EscOwner.Menu : DeathLogOpen ? EscOwner.DeathLog : EscOwner.OpenMenu;
            if (MenuOpen) return EscOwner.Menu;
            if (BattleMenuOpen) return EscOwner.BattleMenu;
            if (PlaybackActive) return EscOwner.OpenMenu;   // B34b（Q572）：播放中只有 ESC 开菜单；B52b（Q737）：只读子页开着也一样
            if (DialogueLocked) return EscOwner.OpenMenu;
            if (BattleFullscreen) return BattleEscOwner();
            return NormalEscOwner();
        }
    }

    /// <summary>全屏战斗可关闭子层（同 <see cref="BattleEscape"/> 的顺序；右栏查看敌人／队友不算子层，见 <see cref="BattleHasEscLayer"/>）。</summary>
    private EscOwner BattleEscOwner()
    {
        if (!BattleHasEscLayer) return EscOwner.OpenMenu;
        if (PendingDrop != null) return EscOwner.DropQty;
        if (MedTrayOpen) return EscOwner.MedTray;
        if (Pop != null) return EscOwner.Pop;
        if (StatusPinned != null) return EscOwner.Status;
        if (BattleDrawer == "help") return EscOwner.BattleHelp;
        if (BattleDrawer != null) return EscOwner.BattleDrawer;
        if (BattleLockNoteOpen) return EscOwner.LockNote;   // B47b（Q619）：锁级说明、选号位草稿都在阅读区之上
        if (BattleSwapAiming) return EscOwner.SwapDraft;
        if (BattleInfoPage != null) return EscOwner.BattleInfo;
        if (BattleAction != null) return EscOwner.BattleAction;
        return EscOwner.OpenMenu;
    }

    /// <summary>
    /// 常态可关闭的子层，每次只退一级：数量框 → 状态浮层 → 居中局部盘 → 就近操作浮窗 → 鸟瞰说明/鸟瞰 → 点火工具菜单 → 食饮与交接浮窗 → 整备子层
    /// → 面板里的选中 → 系统说明逐层 → 面板 → 人物二级页 → 清选中 → 说明里挂着的食饮草稿。（原 GameScreen.NormalLayer／NormalStep 的顺序，B43 移到这里同源。）
    /// </summary>
    public EscOwner NormalEscOwner()
    {
        if (EndedLog != null) return EscOwner.EndedLog;   // B34 试玩修复 B2：收束后的只读战斗记录页在最上层
        if (PendingDrop != null) return EscOwner.DropQty;
        if (PendingChoice != null) return EscOwner.DropChoice;   // B64b2（S07 D14）：选择层在最高可交互层，Esc 关闭回原来源
        if (PendingUseFor != null) return EscOwner.UseFor;   // B65a（S07 D12）：「用于…」层同在最高可交互层，Esc 只关这一层
        if (SiteQtyItem != null && Panel == SitePanel) return EscOwner.SiteQty;   // B57b 试玩修复 2：Esc 只关数量窗（最上一层）
        if (StatusPinned != null) return EscOwner.Status;
        // B60（S01／S14 Q1038 C、S11／S14 Q1030）：中央行动进度浮窗在最上层时，背景（面板、选中、局部盘）不承接 Esc——Esc 只打开游戏菜单（S14 Q322
        // 行动推进和暂停均可），不收被遮住的层；浮窗退出后按届时状态恢复原逐层顺序（B60a Q1100 起没有例外开放行）
        if (ProgressLock) return EscOwner.OpenMenu;
        if (BookmarkPicking) return EscOwner.BookmarkPick;   // B63b：数字层是刚打开的一层，先收它（卡下操作窗等其余层留着）
        if (Discarding != null && ShelfSelectionKind) return EscOwner.Discard;   // B53a：右栏丢弃子区是最近打开的一层——先逐层退，再收选卡盘／清选中
        if (Discarding is { ListHost: not null }) return EscOwner.Discard;   // B53b：清单行末开的子区同样先逐层退，再关所在窗口
        if (DiskMaskShown) return EscOwner.Disk;
        if (Pop != null) return EscOwner.Pop;
        if (Panel == "map" && MapPicked != null && SourceItem == null) return EscOwner.MapPick;
        if (IgniteMenuOpen) return EscOwner.Ignite;
        if (FeedPending != null && Panel != "help") return EscOwner.Feed;
        if (GearHasSubLayer) return EscOwner.GearSub;
        if (Panel == FireMenuPanel && FireMenuLevel > 0) return EscOwner.FacBack;
        if (Panel == "growth" && PracticeOpen) return EscOwner.PracticeBack;
        if (Panel != null && Panel != "help" && Panel != FireMenuPanel && !CardPopCovered && ShelfSelectionKind) return EscOwner.PanelSelection;
        if (Panel == "help") return EscOwner.HelpBack;
        if (Panel != null) return EscOwner.Panel;
        if (CharPage != null && DetailTab == DetailTab.Character) return EscOwner.CharPage;
        if (Selected.Kind != SelectionKind.None) return EscOwner.Selection;
        if (FeedPending != null) return EscOwner.FeedTail;
        return EscOwner.OpenMenu;
    }

    /// <summary>居中局部盘里的「取消／关闭」此刻承接 Esc（盘只有一个，所以盘里的取消即是这一层）。</summary>
    public bool EscOnDisk => EscOwner is EscOwner.Disk or EscOwner.Pop or EscOwner.Ignite or EscOwner.Feed;

    /// <summary>系统说明正文「‹ 返回」此刻承接 Esc（B36a Q890 B、Q899 A：显示条目正文时 Esc 先回所属主题）。</summary>
    public bool EscOnHelpBack => (EscOwner == EscOwner.HelpBack || EscOwner == EscOwner.BattleHelp) && HelpEntry != null;

    /// <summary>系统说明独立退出（关闭／返回）此刻承接 Esc（主题摘要或9主题总览时，退一层就是退出说明回原入口）。</summary>
    public bool EscOnHelpClose => (EscOwner == EscOwner.HelpBack || EscOwner == EscOwner.BattleHelp) && HelpEntry == null;
}
