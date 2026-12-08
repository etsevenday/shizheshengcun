using System.Collections.Generic;
using System.Text;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B63a2「按名称」排序的拼音键（S06 D19「名称读卡面公开名称，简体中文按拼音升序」；02 Q1061 按 A：数字开头排最前，再字母，再汉字按拼音；
    /// 多音字按该词常用读音（行军 xíng、长效 cháng、重型 zhòng）；括号里的字照样参与比较（白 bai＜蓝 lan＜绿 lü））。
    /// 网页开着 InvariantGlobalization，没有中文排序规则，所以在内核手写本作物品名用到的全部汉字（配置物品名、水瓶三态名、活性物质分卡标题）；
    /// 测试保证每个公开名称的每个汉字都有键。只作显示排序，不进存档。
    /// </summary>
    public static class ShelfPinyin
    {
        /// <summary>单字默认读音（字母＋声调数字，ü 写 v，轻声 5）。</summary>
        private const string Table =
            "上shang4 下xia4 业ye4 件jian4 休xiu1 伤shang1 体ti3 作zuo4 侦zhen1 便bian4 信xin4 修xiu1 倒dao4 光guang1 具ju4 养yang3 兽shou4 册ce4 军jun1 净jing4 " +
            "刀dao1 分fen1 创chuang1 制zhi4 刺ci4 剂ji4 前qian2 剑jian4 加jia1 务wu4 勋xun1 勤qin2 包bao1 匠jiang4 医yi1 压ya1 厨chu2 叠die2 口kou3 台tai2 " +
            "号hao4 合he2 吊diao4 哨shao4 器qi4 围wei2 固gu4 土tu3 均jun1 块kuai4 坠zhui4 型xing2 垫dian4 塑su4 壳ke2 壶hu2 备bei4 复fu4 外wai4 头tou2 " +
            "套tao4 子zi3 学xue2 守shou3 定ding4 实shi2 室shi4 密mi4 察cha2 导dao3 尸shi1 属shu3 工gong1 已yi3 巾jin1 布bu4 帆fan1 带dai4 干gan1 应ying4 " +
            "废fei4 弓gong1 引yin3 弩nu3 弹dan4 征zheng1 徽hui1 心xin1 急ji2 性xing4 恢hui1 战zhan4 房fang2 手shou3 打da3 抗kang4 折zhe2 护hu4 拳quan2 拼pin1 " +
            "持chi2 指zhi3 挥hui1 捷jie2 接jie1 提ti2 援yuan2 搜sou1 携xie2 撑cheng1 撬qiao4 操cao1 支zhi1 效xiao4 救jiu4 教jiao4 料liao4 斧fu3 旅lv3 旗qi2 " +
            "无wu2 时shi2 易yi4 暴bao4 服fu2 木mu4 未wei4 术shu4 机ji1 材cai2 束shu4 板ban3 果guo3 枪qiang1 柴chai2 标biao1 校jiao4 根gen1 械xie4 棍gun4 " +
            "棒bang4 植zhi2 橡xiang4 止zhi3 步bu4 武wu3 毒du2 水shui3 池chi2 油you2 泻xie4 洁jie2 活huo2 浸jin4 消xiao1 液ye4 清qing1 滤lv4 火huo3 灯deng1 " +
            "炉lu2 炖dun4 炭tan4 烤kao3 焦jiao1 煎jian1 煮zhu3 熟shu2 片pian4 物wu4 特te4 犬quan3 狼lang2 猎lie4 猪zhu1 环huan2 理li3 瓶ping2 生sheng1 用yong4 " +
            "甲jia3 电dian4 疗liao2 病bing4 白bai2 皂zao4 的de5 皮pi2 盐yan2 盘pan2 盾dun4 矛mao2 矢shi3 短duan3 石shi2 矿kuang4 砍kan3 破po4 硬ying4 磨mo2 " +
            "示shi4 稳wen3 空kong1 章zhang1 端duan1 笔bi3 符fu2 简jian3 管guan3 箭jian4 箱xiang1 簧huang2 粉fen3 粥zhou1 粮liang2 精jing1 素su4 索suo3 紧jin3 纤xian1 " +
            "纱sha1 线xian4 组zu3 终zhong1 绑bang3 给ji3 绝jue2 绳sheng2 维wei2 绷beng1 绿lv4 缘yuan2 缝feng2 罐guan4 罗luo2 耐nai4 聚ju4 肉rou4 肥fei2 背bei4 " +
            "胶jiao1 脏zang1 腐fu3 膏gao1 舞wu3 色se4 芯xin1 草cao3 药yao4 菌jun1 营ying2 蓝lan2 行xing2 衡heng2 衣yi1 补bu3 表biao3 衬chen4 袋dai4 装zhuang1 " +
            "裤ku4 警jing3 计ji4 记ji4 诊zhen3 试shi4 谷gu3 豆dou4 败bai4 质zhi4 贴tie1 路lu4 轻qing1 远yuan3 遮zhe1 配pei4 酱jiang4 采cai3 重zhong4 野ye3 " +
            "量liang4 金jin1 鉴jian4 钉ding1 钢gang1 铁tie3 铺pu1 锅guo1 锤chui2 镇zhen4 镜jing4 长chang2 闪shan3 防fang2 陶tao2 随sui2 障zhang4 集ji2 雨yu3 零ling2 " +
            "霰xian4 革ge2 食shi2 饮yin3 饼bing3 首shou3 验yan4 鹿lu4 黏nian2 鼓gu3";

        /// <summary>
        /// 词内读音与单字默认不同的多音字（Q1061 A「多音字按该词常用读音」）：弹簧 tán、分量 fèn。
        /// 行军／行路／行旅 xíng、长效／长枪／长裤 cháng、重型 zhòng 与单字默认相同，不另列。
        /// </summary>
        private static readonly (string word, string[] syllables)[] Words =
        {
            ("弹簧", new[] { "tan2", "huang2" }),
            ("分量", new[] { "fen4", "liang4" }),
        };

        private static readonly Dictionary<char, string> Chars = Parse();

        private static Dictionary<char, string> Parse()
        {
            var d = new Dictionary<char, string>();
            foreach (var e in Table.Split(' '))
                if (e.Length > 1) d[e[0]] = e.Substring(1);
            return d;
        }

        /// <summary>单字默认读音；表里没有为 null。</summary>
        public static string? Of(char c) => Chars.TryGetValue(c, out var p) ? p : null;

        /// <summary>是不是比较时略去的符号（括号、间隔号、空白；括号里的字照样参与比较，Q1061 A）。</summary>
        public static bool IsMark(char c) => c is '（' or '）' or '(' or ')' or '·' or '・' or ' ' or '　' or '-' or '—';

        private static bool IsHan(char c) => c >= '一' && c <= '鿿';

        /// <summary>名称里表中没有读音的汉字（测试用：每个公开名称都应为空）。</summary>
        public static List<char> Missing(string name)
        {
            var miss = new List<char>();
            foreach (var c in name)
                if (IsHan(c) && Of(c) == null) miss.Add(c);
            return miss;
        }

        /// <summary>
        /// 按序数比较即得「数字＜字母＜汉字拼音」的键：每个字一段，段首类别 0 数字、1 字母（不分大小写）、2 汉字（拼音＋声调＋原字，同音同调按字码）、3 其他，
        /// 段尾 \u0001 分隔（短的拼音先于以它开头的长拼音，xi＜xian）。符号略去。
        /// </summary>
        public static string Key(string name)
        {
            var sb = new StringBuilder();
            var i = 0;
            while (i < name.Length)
            {
                var c = name[i];
                if (IsMark(c)) { i++; continue; }
                var word = MatchWord(name, i);
                if (word != null)
                {
                    for (var k = 0; k < word.Value.syllables.Length; k++)
                        sb.Append('2').Append(word.Value.syllables[k]).Append(name[i + k]).Append('\u0001');
                    i += word.Value.word.Length;
                    continue;
                }
                if (c >= '0' && c <= '9') sb.Append('0').Append(c);
                else if (c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z') sb.Append('1').Append(char.ToLowerInvariant(c));
                else if (Of(c) is string py) sb.Append('2').Append(py).Append(c);
                else sb.Append('3').Append(c);
                sb.Append('\u0001');
                i++;
            }
            return sb.ToString();
        }

        private static (string word, string[] syllables)? MatchWord(string name, int at)
        {
            foreach (var w in Words)
                if (string.CompareOrdinal(name, at, w.word, 0, w.word.Length) == 0) return w;
            return null;
        }
    }
}
