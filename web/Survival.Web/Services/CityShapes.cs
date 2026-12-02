using System.Globalization;

namespace Survival.Web.Services;

/// <summary>
/// B36b（Q809 A、R117；S14「2026-11-16 B36 Q806—Q833」Q809）：三城鸟瞰建筑轮廓热区数据。
/// 轮廓坐标原样取自离线评审稿分支提交 a9b93f0 的「doc/策划案/重墨V2离线评审 v1.0/资料/生成界面.cjs」456—460 行 cityShapes（按地点 ID），
/// 坐标系是 1065×583：场景图 scene-01／02／03（1280×720）居中覆盖裁切后的画面（同稿 472 行 xMidYMid slice）。
/// 只决定画在哪、点哪里算哪栋楼；不改地图数据、路线或可达性（道路仍只画内核给的真实已知边）。
/// </summary>
public static class CityShapes
{
    /// <summary>轮廓坐标系宽（a9b93f0 稿 1065×583 底图框）。</summary>
    public const int W = 1065;
    /// <summary>轮廓坐标系高。</summary>
    public const int H = 583;

    /// <summary>地点 ID → 多边形路径（a9b93f0 生成界面.cjs 456—460 行原样）。</summary>
    public static readonly IReadOnlyDictionary<string, string> Paths = new Dictionary<string, string>
    {
        // 营区
        ["h01_gate"] = "M429 408L467 402 470 382 518 382 522 399 644 409 653 399 699 405 703 422 749 425 749 530 426 526Z",
        ["h02_square"] = "M490 311L524 301 553 306 583 304 616 319 623 344 597 357 526 355 491 342Z",
        ["h03_workshop"] = "M110 253L159 207 371 205 408 240 404 303 338 324 138 312Z",
        ["h06_shelter"] = "M61 135L103 111 251 88 320 102 318 165 278 190 85 218 72 198Z",
        ["h04_infirmary"] = "M469 122L513 105 518 78 566 74 576 111 621 115 626 97 682 95 693 112 735 126 733 225 681 243 476 231Z",
        ["h05_appraisal"] = "M207 94L270 66 416 54 448 73 450 141 324 181 323 107Z",
        // 教会
        ["c02_church"] = "M377 184L425 173 427 151 476 151 478 173 540 185 538 266 504 281 391 262Z",
        ["c04_alms"] = "M92 218L190 177 336 178 375 204 367 283 298 307 120 309Z",
        ["c05_admonition"] = "M679 219L715 189 802 184 832 202 829 282 792 304 682 286Z",
        ["c06_archive"] = "M798 281L864 239 948 246 987 277 981 360 918 385 797 351Z",
        ["c07_sanctuary"] = "M408 126L458 62 532 54 572 27 609 61 658 74 660 7 732 10 736 85 790 109 790 161 742 182 677 190 630 255 528 267 505 189 421 182Z",
        // 科学院
        ["r02_academy"] = "M394 448L428 417 469 431 472 460 591 462 613 429 660 439 657 563 393 563Z",
        ["r04_reception"] = "M269 43L349 29 489 26 510 47 508 177 476 217 319 215 274 179Z",
        ["r05_testing"] = "M666 91L729 75 866 85 877 105 918 106 947 127 932 238 834 242 777 197 661 174Z",
        ["r06_archive"] = "M68 271L128 229 245 231 328 265 339 350 266 396 93 372Z",
        ["r07_workshop"] = "M548 318L619 282 707 285 808 323 867 357 859 431 789 462 610 445 556 403Z",
        ["r08_observation"] = "M39 143L67 113 234 105 281 122 282 207 250 237 107 246 51 216Z",
    };

    /// <summary>这栋楼有没有轮廓数据。</summary>
    public static bool Has(string id) => Paths.ContainsKey(id);

    /// <summary>多边形顶点（路径里的数对，按顺序）。</summary>
    public static IReadOnlyList<(double X, double Y)> Points(string id)
    {
        var nums = Paths[id].Split(new[] { 'M', 'L', 'Z', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToList();
        var pts = new List<(double, double)>();
        for (var i = 0; i + 1 < nums.Count; i += 2) pts.Add((nums[i], nums[i + 1]));
        return pts;
    }

    /// <summary>多边形面积（鞋带公式，取绝对值）。</summary>
    public static double Area(string id)
    {
        var p = Points(id);
        double a = 0;
        for (var i = 0; i < p.Count; i++) { var (x1, y1) = p[i]; var (x2, y2) = p[(i + 1) % p.Count]; a += x1 * y2 - x2 * y1; }
        return Math.Abs(a) / 2;
    }

    /// <summary>
    /// 形心（楼心）：路线端点与名牌锚点。17 栋的形心都在本栋多边形内、不落在别栋里（开工前核对已算过）。
    /// </summary>
    public static (double X, double Y) Centroid(string id)
    {
        var p = Points(id);
        double a = 0, cx = 0, cy = 0;
        for (var i = 0; i < p.Count; i++)
        {
            var (x1, y1) = p[i];
            var (x2, y2) = p[(i + 1) % p.Count];
            var cr = x1 * y2 - x2 * y1;
            a += cr; cx += (x1 + x2) * cr; cy += (y1 + y2) * cr;
        }
        a /= 2;
        return (cx / (6 * a), cy / (6 * a));
    }

    /// <summary>
    /// 绘制与命中的先后（B36b 按 A 处理的次要细节 2）：面积大的先画、小的后画——轮廓重叠处归面积小的那栋（后画的在上层接点击）。
    /// 面积相同按地点 ID 定序，结果稳定。
    /// </summary>
    public static IEnumerable<string> PaintOrder(IEnumerable<string> ids) =>
        ids.Where(Has).OrderByDescending(Area).ThenBy(x => x, StringComparer.Ordinal);

    /// <summary>某点是否在多边形内（射线法）；测试与命中核对用。</summary>
    public static bool Contains(string id, double x, double y)
    {
        var p = Points(id);
        var inside = false;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
        {
            var (xi, yi) = p[i];
            var (xj, yj) = p[j];
            if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
        }
        return inside;
    }

    /// <summary>百分比（相对 1065×583 底图框），两位小数、不带区域格式。</summary>
    public static string PctX(double x) => (x * 100.0 / W).ToString("0.##", CultureInfo.InvariantCulture);
    public static string PctY(double y) => (y * 100.0 / H).ToString("0.##", CultureInfo.InvariantCulture);
}
