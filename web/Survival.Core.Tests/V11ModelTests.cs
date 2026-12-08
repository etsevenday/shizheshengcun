using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 策划提交 5493951（M69）：配置与数据模型——随身五张根物品卡上限（S06 §8）、去掉复煮继承期限（Q16、S11 §10）、
/// 首战操作附注按 N01 §3.1 新流程、加工进程的受热保护标记与存档版本 8。
/// </summary>
public class V11ModelTests : TestBase
{
    [Test]
    public void Config_MaxRootCards5_ReboilNoInheritance_TutorialNote()
    {
        Assert.That(Cfg.Carry.MaxRootCards, Is.EqualTo(5), "S06 §8：随身最多5张根物品卡");
        Assert.That(Cfg.Carry.HardGrams, Is.EqualTo(30000), "原30公斤上限保持，与五卡同时校验");
        var note = Cfg.Story.Dialogues.Single(d => d.Id == "tutorial_arrive").Note;
        // BM7a（S14 Q629、N02 附录与逐字稿 Q629—Q636 表）：首战 guide 附注整句换新稿（原 N01 §3.1／N02 B38 句被取代）
        Assert.That(note, Is.EqualTo(BM7aTeachingTextTests.TutorialArriveNote), "S14 Q629 首战操作附注新句");
        Assert.That(note, Does.Not.Contain("执行”"), "不再要求另点“执行”");
        Assert.That(GameState.CurrentSchema, Is.EqualTo("65"), "B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B59b 晾制留位原料与烹饪中原料冻结保鲜、58→59（S11 §Q769、§Q1036）；B56 水每份100毫升、57→58 水份数×5（M1083，S10 文首 B53a Q929）；B51c2a1 陶窑／净水台原料移进设施为 57（S11 Q872 选 B；B53a 晾制旧停止位判因为 56（S11 §Q764 选 A）；B51b 陶窑／净水台全部并行为 55、B51a 生产原料暂停保质与工具本单保障为 54、B50a 腐败物来源账与晾制保护为 53、B47a1 濒死与意志为 52、BM5b2 腐败物为 51、BM5c 探索唯一随机检查段为 50、B41c2 为 49、B41c 为 48、B41b 为 47、B41a 为 46、B32e 为 45、B27c 为 44、B27 为 43、B26a 为 42、B24 为 41、B23 为 40、B22k 为 39、B22c 为 38、B22b 为 37、B22h 为 36、B22g 为 35、B22 为 34、B21 为 33、B20 为 32、B19 为 31、B18 为 30、B17 为 29、B16 为 28、B15 为 27、B14 为 26、B13d 为 25、B13c 为 24、B13b 为 23、B13 为 22、B12 为 21、B11 为 20、B10a 为 19、B8c 为 18、B8b 为 17、B8a 为 16、B8 为 15、B7d 为 14、B7b 为 13、B6 为 12）；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 \"64\"");   // B57b 改期望：存档升 60（59→60 进行中建造迁成工地，SaveMigrator.From59To60；S09 文首 Q935 B）：原 "59"；B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"
    }

    [Test]
    public void RootCards_StacksBatchesToolsPot()
    {
        var s = New();
        // 新局随身：锅、打火器
        Assert.That(E.RootCardCount(s), Is.EqualTo(2));
        E.DebugGive(s, "wood", 25);   // 堆叠上限20：25份占2张
        Assert.That(E.RootCardCount(s), Is.EqualTo(4));
        E.DebugGive(s, "wood", 10);   // 35份仍是2张
        Assert.That(E.RootCardCount(s), Is.EqualTo(4));
        E.DebugGive(s, "wood", 6);    // 41份→3张
        Assert.That(E.RootCardCount(s), Is.EqualTo(5));

        // 锅连同内容只算1张
        var t = New();
        var pot = First(t, "pot");
        E.DebugGive(t, "clean_water", 2, "camp");
        Assert.That(E.DoInstant(t, InstantRequest.FillPot(First(t, "clean_water", "camp").InstanceId, pot.InstanceId, 2)).Ok, Is.True);
        Assert.That(E.RootCardCount(t), Is.EqualTo(2), "锅与锅里的水合计1张");

        // 不同到期批次分别计数
        var u = New();
        E.DebugGive(u, "canned_food", 1);
        var a = u.Items.Last(i => i.ItemId == "canned_food");
        E.DebugGive(u, "raw_root", 1);
        E.DebugGive(u, "raw_root", 1);
        var roots = u.Items.Where(i => i.ItemId == "raw_root" && i.IsCarried).ToList();
        Assert.That(E.RootCardCount(u), Is.EqualTo(4));
        Assert.That(roots.Count, Is.EqualTo(1), "同批合堆为1张");
        {
            var other = roots[0].Clone();
            other.InstanceId = u.NextInstanceId++;
            other.Count = 1;
            other.ExpiresAt = roots[0].ExpiresAt + 60;
            roots[0].Count -= 1;
            u.Items.Add(other);
            Assert.That(E.RootCardCount(u), Is.EqualTo(5), "同物品不同到期批次各算1张");
        }
        Assert.That(a.IsCarried, Is.True);
    }

    [Test]
    public void RootCards_ReservationSplit_NotCounted()
    {
        var s = New();
        E.DebugGive(s, "wood", 15);
        var before = E.RootCardCount(s);
        var w = s.Items.First(i => i.ItemId == "wood" && i.IsCarried);
        // 模拟制作预留拆堆：拆出5份标记预留，仍在随身
        w.Count -= 5;
        var r = w.Clone();
        r.InstanceId = s.NextInstanceId++;
        r.Count = 5;
        r.ReservedBy = 99;
        s.Items.Add(r);
        Assert.That(E.RootCardCount(s), Is.EqualTo(before), "制作预留临时拆堆不算新卡（开发假设 H1）");
    }

    [Test]
    public void HeatProtected_RoundTripsInSave()
    {
        var s = New();
        s.Locations["camp"].Facility.Processes.Add(new FacilityProcess { ProcessId = "roast_root#1", RecipeId = "roast_root", TargetInstanceId = 5, HeatProtected = true });
        var json = SaveSerializer.Serialize(s);
        var back = SaveSerializer.Deserialize(json, Cfg);
        Assert.That(back.Locations["camp"].Facility.Processes.Single().HeatProtected, Is.True);
        Assert.That(back.SchemaVersion, Is.EqualTo(GameState.CurrentSchema));
    }
}
