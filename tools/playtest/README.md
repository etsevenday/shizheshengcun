# 可重放试玩场景（tools/playtest）

`run.mjs` 一个进程跑完一组场景：本机 Chrome 无头运行，每个「场景 × 分辨率」用独立的浏览器上下文（存档互不干扰），默认 8 个任务并行（2026-12-06 起，以前 3）。零依赖，只要 Node 18+ 和 Chrome／Edge。

| 文件 | 用途 |
| --- | --- |
| `run.mjs` | 场景执行器（本文件说明） |
| `png.mjs` | 零依赖 PNG 读写与逐像素对比 |
| `cdp.mjs` | 旧的单步驱动（代理一步一条命令探索用，保留） |
| `serve.mjs` | 本地 Release 包静态服务器 |
| `scenarios/*.json` | 场景；`scenarios/_lib/*.json` 是可复用的步骤片段 |
| `fixtures/*.json` | 存档局面（localStorage 快照）；`fixtures/build/*.json` 是造它们的场景 |
| `out/` | 输出（已 gitignore）：`out/baseline/` 截图基线，`out/runs/<时间>/` 每次结果 |

## 跑

```bash
dotnet publish web/Survival.Web -c Release -o publish/local
```

```bash
node tools/playtest/serve.mjs start
```

```bash
node tools/playtest/run.mjs
```

- 不带参数跑 `scenarios/` 下全部（下划线开头的不算）；也可写文件名或名字：`run.mjs b53a-discard smoke-panels`。
- 常用选项：`--base <地址>`（默认用 `serve.mjs start` 为本仓库 publish/local/wwwroot 记下的实际地址，没有就 http://localhost:5199）、`--quick`（快速档，见下）、`--sizes 1280x720`（只跑一档；场景自己写了 `sizes` 的不受它限制）、`--jobs 8`（默认 8）、`--keep-going`（某步失败后继续）、`--headful`（看着它跑）、`--update-baseline`（界面有意改动后重置截图基线）。
- 退出码：全部通过 0，否则 1。控制台最后打印摘要；同样内容写在 `out/runs/<时间>/summary.txt`，完整记录在 `results.json`。
- 端口：Chrome 调试口默认 9350（`PLAYTEST_RUN_PORT` 可改），与 `cdp.mjs` 的 9333 不冲突，可以同时用。**同时跑两个 `run.mjs`（如全量在跑时另试一个场景）必须给后起的那个设别的口**（`PLAYTEST_RUN_PORT=9361 node tools/playtest/run.mjs …`），否则两边抢同一个口，先起的那次会没有结果（2026-12-07 实测）。
- **不要和变异测试（`tools/stryker-batch.py`）同时跑**：两边都吃 CPU，场景的固定等待会被挤歪；B71 首轮同时跑，全量 102 项用了 827 秒，偶发失败也更多。

### 快速档与三档全量（2026-12-06 起）

| | 命令 | 跑什么 | 用时（61 个场景，本机） | 能不能作推送依据 |
| --- | --- | --- | --- | --- |
| 快速档 | `node tools/playtest/run.mjs --quick` | 每个场景只跑最挤的 1280×720 一档；场景自己写了 `sizes` 的（如带 1366×768 的）只跑它列的最小一档 | 约 4 分钟（2026-12-06 实测 248 秒，并发 8） | **不能** |
| 三档全量 | `node tools/playtest/run.mjs` | 每个场景 1280×720、1600×900、1920×1080 三档（自带 `sizes` 的按它自己列的） | 约 12 分钟（2026-12-06 实测 726 秒，并发 8） | 能（对最终包跑、无失败、无「错」） |

- 快速档的摘要第一行（控制台和 `summary.txt`）开头写着「【快速档：…不能作推送依据】」，`results.json` 里 `"quick": true`。
- 流程里的用法（`/git-watch` §4.1、`/design-dev` 第 4、5、7 步、`/feedback` 第 4 步）：打包后的**首轮回归**跑快速档，尽早发现回归；试玩代理写的**新场景**仍要三档跑通；**推送前必须对最终包跑三档全量**，无失败、无「错」才能推。首轮之后没修过、包没变，也要对这个包补跑一次三档全量——快速档结果、对更早的包跑的结果都不算。

## 每一步后自动检查

| 检查 | 级别 | 说明 |
| --- | --- | --- |
| 控制台错误、未捕获异常、资源加载失败、Blazor 错误条 | 错 | 场景可写 `"allowErrors": ["正则"]` 放过已知的 |
| 横向溢出 | 错 | 元素超出视口左右边，且没有被一个在视口内的滚动／裁切容器兜住 |
| 关键元素不可见 | 错 | 场景 `watch` 里列的选择器：存在时必须完整在视口内、中心没被别的元素盖住（默认只看第一个匹配；`{"sel": "…", "all": true}` 看全部）。对白遮罩盖着时不查 |
| 点击目标被盖住 | 错 | 点击前先把目标滚进视口、等它停稳（最多 1 秒，见下「出手前停稳」）；停稳后中心仍被别的元素挡住就记一条（这时真实点击会落在挡住它的元素上） |
| 字号过小 | 警 | 视口内可见文字字号 < `minFont`（默认 12px） |
| 文字被截断 | 警 | `overflow: hidden` 的文字内容比可见宽度长、又没有省略号 |
| 截图与基线不同 | 警 | `shot` 步与 `out/baseline/` 逐像素比，变化比例 > `threshold`（默认 0.2%）时出差异图（变化处红色） |

同一问题在一个任务里只记一条，带「首见第几步、共几次」。

## 场景文件

```json
{
  "desc": "一句话说明＋来源（开发记录哪一节）",
  "batch": "B53a",
  "fixture": "discard-kit",
  "watch": ["pt=discard", "pt=discard-confirm"],
  "steps": [
    { "use": "continue" },
    { "click": "pt=shelf-ground >> pt=card-berry", "label": "选地面野果" },
    { "expect": "pt=discard", "inView": true },
    { "key": "Space" },
    { "expect": "pt=shelf-ground >> pt=card-berry", "text": "×8" },
    { "shot": "berry-sub" }
  ]
}
```

顶层可选：`fixture`（起点存档，不写就是空存档开 `url`）、`url`（默认 `/?dev=1`）、`sizes`、`watch`、`minFont`、`allowErrors`、`shotThreshold`、`autoDialogue`（默认 true，见下）、`checks: false`（关掉自动检查）。

### 选择器

用 ` >> ` 串起来逐层缩小范围，每段是下面之一：

- `pt=名字` → `[data-pt="名字"]`。**首选**：界面上专门给场景用的稳定标记，只加属性、不影响行为和样式。
- 现成的 `data-*`／`id`（CSS）：如 `#fac-kiln`、`#mn-field`、`[data-recipe=build_kiln]`、`[data-station-take]`、`[data-remains^=dev_b53b_recovery]`、`[aria-label=展开成员]`。
- `text=子串`／`text==全文`：按可见文字找（空白折成一个空格），取包含它的最小元素，落在按钮里就取按钮。**文案会被文案策划改，只在没有别的办法时用**（开发入口按钮的文字不归文案策划，可以用）。

已加的 `data-pt`：`shelf-ground`／`shelf-carried`（地面／随身卡片区）、`card-{物品id}`（物品卡，锅是 `card-pot`）、`discard`／`discard-water`／`discard-sub`／`discard-qty`／`discard-all`／`discard-cancel`／`discard-minus`／`discard-plus`／`discard-next`／`discard-back`／`discard-confirm`（丢弃子区）、`row-discard`／`row-discard-water`（人物页清单行末丢弃）、`map-depart`／`map-next`／`map-abort`（地图路线区）、`city-depart`／`city-next`（城市层）、`craft-start`（开始制作；B57b 起现场建造没有这个键）、`site-place`／`site-card`／`site-panel`／`site-invest`／`site-qty-*`／`site-start`／`site-demolish`／`site-pick-row` 等（B57b 持续工地，全表见 doc/开发记录/B57b 持续工地.md 开发假设 13）、`station-load`（设施投料）、`start-new`／`start-new-confirm`（标题页）。需要新的就在 Razor 上加 `data-pt="…"`；注意有些网页接线测试按整段源码字符串断言，属性插进被断言的那段会让测试变红，换个位置（放在被断言的片段之外）或改用现成标记。

### 步骤

| 步骤 | 写法 | 说明 |
| --- | --- | --- |
| open | `{"open": "/?dev=1"}` | 接在 `--base` 后面 |
| reload | `{"reload": true}` | |
| size | `{"size": "1280x720"}` | 中途改视口 |
| loadSave | `{"loadSave": "new-game"}` | 清空 `survival.*` 再写入 fixture，然后开 `url`（停在标题页） |
| saveFixture | `{"saveFixture": "名字", "note": "说明"}` | 只在加了 `--write-fixtures` 时写 `fixtures/名字.json` |
| click／dblclick／rclick | `{"click": "选择器", "nth": 0}` | 等它出现并可用（最多 `timeout` 毫秒，默认 5000），滚进视口后按真实鼠标点中心 |
| hover | `{"hover": "选择器"}` 或 `[x, y]` | |
| press | `{"press": "选择器", "ms": 1000, "at": [0.5, 0.08]}` | 按住一段时间再松手（B63a1 长按连续转移）：`ms` 按住毫秒（默认 1000）；`at` 按在元素矩形里的比例位置（贴上边／下边）；`"touch": true` 用触屏按；`"rclickAfter": 毫秒` 按住这么久后另按一下右键；`holdEval`／`holdEquals` 松手前求值并断言 |
| drag | `{"drag": "选择器", "to": "选择器"}` | 坐标也行；`"shift": true` 按住 Shift 松手（拖放数量框）；`"holdEval": "JS", "holdEquals": 值` 在落点悬停 `hold` 毫秒（默认 200）后、松手前求值并断言（看高亮／禁止标／拖影短句）；起拖后界面会重排，落点在第 4 步和倒数第 2 步（先等 200ms）按当时位置重取，`"noRelocate": true` 关掉；`"steps"`／`"stepMs"` 放慢拖动（默认 12 步×16ms，试贴边自动滚动用 40×25）；`"toAt": [0.5, 0.97]` 落点取 to 元素矩形里的比例位置（贴下沿）；`"dwell": 400` 起拖后先在源卡处停这么久再走（自动滚动要先在滚动区内停满 280ms） |
| wheel | `{"wheel": "选择器", "dy": 300, "shift": false}` | |
| key | `{"key": "Escape", "repeat": 1}` | 支持 `ctrl+s` 这类组合；小键盘数字写 `Numpad1`…`Numpad9`／`Numpad0`（发出的 key 是数字本身、code 为 NumpadN，B63b） |
| type | `{"type": "文字"}` | |
| select | `{"select": "选择器", "value": "h02_square"}` | 下拉框，按 value（找不到再按显示文字） |
| wait／waitGone | `{"wait": 500}`、`{"wait": "选择器"}`、`{"waitGone": "text=行动进行中", "timeout": 90000}` | 等出现／消失 |
| expect | `{"expect": "选择器", "text": "…", "textIs": "…", "count": 2, "absent": true, "disabled": false, "inView": true}` | 条件不满足时在 `timeout`（默认 4000）内重试；`inView` 不滚动、要求完整可见且没被盖住 |
| expectText／expectNoText | `{"expectText": ["…", "…"], "in": "选择器"}` | 页面（或范围内）文字包含／不包含 |
| eval | `{"eval": "JS 表达式", "equals": 值}` | 不写 `equals` 时要求为真；`"noAssert": true` 只记录值；结果要等过渡／异步渲染才成立时写 `"timeout": 毫秒`，限时内轮询到成立为止，到点仍不成立照常失败 |
| shot | `{"shot": "名字", "mask": ["选择器"], "clip": "选择器", "threshold": 0.002, "settle": 400}` | 截图并与基线比；`mask` 把会变的区域藏掉（如存档时间），`clip` 只截某个元素 |
| dump | `{"dump": "名字"}` | 把可交互元素（含 `data-pt`、坐标、禁用／视口外／被盖住）和页面文字写到 `dumps/`，写场景时找选择器用 |
| note | `{"note": "…"}` | 只是分段说明 |
| use | `{"use": "continue"}` | 展开 `scenarios/_lib/continue.json` 的步骤 |

每一步都可加：`label`（结果里显示的名字）、`optional: true`（失败只记录不中断）、`sizes: ["1280x720"]`（只在这些分辨率跑）、`checks: false`、`while: "选择器"`／`until: "选择器"`（重复这一步直到那个元素消失／出现，最多 `max` 次）。

**对白**：剧情对白会随各种首次行为插进来。场景默认在每个动作步前后把对白按空格读完（结果里记 `autoDialogueLines`）。要测对白本身写 `"autoDialogue": false`，或在那一步写 `"dialogue": true`。

**出手前停稳（2026-12-07 起）**：`click`／`dblclick`／`rclick`／`hover`／`drag`（起点与落点）／`wheel` 找到目标后，先等它停稳再出手——同一个元素（没被重画替换）的矩形连续两帧不变、最近 50ms 没有滚动、DOM 安静 50ms（DOM 一直在变时矩形稳 100ms 也算），最多 1 秒，然后按停稳那一刻的坐标出手、判遮挡。治「在地图上定位」后地图还在居中就去点节点、点中画布的偶发。停稳后仍被盖住照样报「点击目标被盖住」。其余等待（动作后两帧＋150ms、截图前 400ms 等）仍是固定值。每个任务在 `results.json` 的 `waits.steady` 里记停稳等待的次数、总毫秒、封顶次数。

### 步骤片段（`scenarios/_lib/`）

| 名字 | 做什么 |
| --- | --- |
| `new-game` | 标题页新游戏、读完开场对白 |
| `continue` | 标题页继续游戏 → 读取存档 → 读完对白（读 fixture 后用） |
| `dlg` | 有对白就读完 |
| `save-to-title` | Esc 到游戏菜单 →「保存并返回标题」。自动存档每 5 分钟才写一次，读档往返、造 fixture 前都要先这样存 |
| `site-build` | B57b 持续工地：制作页已选中现场建造配方时「放置工地」→ 点灰工地卡 → 每项材料按最多投齐 → 「开始建造」→ 等完工。只给造 fixture 与不测工地本身的场景用；当前区已有别的工地时不要用 |

## 存档 fixture

| 名字 | 局面 |
| --- | --- |
| `new-game` | 新局，开场对白读完，人在临时营地 |
| `stations-built` | 临时营地已建陶窑与固定净水台（空闲），制造 3 级 |
| `discard-kit` | 新局＋B53a 丢弃试用组：地面野果两批、锅（净水 1000＋生肉）；随身壶水 750、1 分钟后到期的野果 |
| `discard-list` | 新局＋B53b 清单丢弃试用组：同伴林昭随身三样、临时营地四种箱 |
| `drying-rack` | 临时营地有晾制架，工位 1 晾制果干中；随身一份腐败物 |
| `city-square` | 营区登记已记，人在营区广场（首次到城已处理） |
| `camp-shelter` | 新局＋临时营地只有遮蔽棚（无床垫），地面剩调试物资余料（`build/70-camp-bed.json` 前半） |
| `camp-bed` | 新局＋临时营地遮蔽棚与已建成床垫（同区可用床位），地面剩调试物资余料（`build/70-camp-bed.json`） |
| `house-bed` | 新局＋临时营地安全屋屋内已铺床垫、人在屋内；营地外部区无棚无床（露天）（`build/80-house-bed.json`） |
| `old58-cook-drying` | **58 版旧档**（用 B59a 包 ff8ee888 造，造法见 `fixtures/build-old58/`，不在 `build/` 顺序重造里）：晾制架工位2余料生肉、火堆锅里生肉受热中 |
| `fire-lit` | `drying-rack`＋地面一批调试物资＋火堆投木材1已点燃（点火 5 分钟已走完），加工位空（`build/95-fire-lit.json`） |
| `fire-pot-roots` | `drying-rack`＋地面一批调试物资＋火堆投木材1已点燃；净水 1000 的锅在火堆加工位、锅里两份生块根，加工位2一份生块根（`build/96-fire-pot-roots.json`） |
| `pot-recipe-fire` | `drying-rack`＋烹饪 5 级＋学会全部做法＋地面锅食谱材料（谷物3、盐1、生肉1）；净水 1000 的锅在火堆加工位（未放食材），火堆投木材2已点燃（`build/97-pot-recipe-fire.json`） |
| `water-kit` | **新局起造**（B61a1 起开局两瓶各500毫升、无水卡）＋林昭同行、学会全部做法、建全部工坊（含医疗台、陶窑、固定净水台）、B53a 丢弃试用组：随身空锅、打火器、分量水壶净水750、瓶装净水500×2；地面金属锅净水1000＋生肉（`build/98-water-kit.json`） |
| `water-station` | `water-kit`＋随身瓶装脏水500×2，地面分量水壶脏水1400、滤材2，没有水卡（S10 B61a2-04 局面，`build/99-water-station.json`） |
| `shelf-view` | `new-game`＋开局金属锅与打火器放在地面＋B63a2 卡行整理组（开发入口「B63a2 卡行整理组」）：地面野果两批（3份新鲜度25%＋5份100%）、空水瓶＋瓶装净水、木材4、石刀、衬垫护具、砍刀、9mm弹6、草药2、狼尸体（新鲜度50%）；随身野果22（占两格）、烤肉1（新鲜度50%）、打火器1，空1格（`build/a0-shelf-view.json`） |
| `old59-build-paused` | **59 版旧档**（用 B57b 前的基线包 d00a6ab4 造，造法见 `fixtures/build-old59/`，不在 `build/` 顺序重造里）：临时营地遮蔽棚建造推进 5 分钟后因健康偏低暂停（59 版没有工地，材料由行动预留），主角健康 0.3 |

重造（按文件名顺序串行跑，后面的以前面的为起点）：

```bash
node tools/playtest/run.mjs tools/playtest/fixtures/build --jobs 1 --write-fixtures
```

- fixture 是 localStorage 快照（自动存档槽＋偏好），不含多页签占用标记。存档带校验和，不要手改；要新局面就写一个 `fixtures/build/NN-名字.json`。
- 存档升版本后旧 fixture 照样能读（读档时按迁移升级），不必每批重造；重造后新局随机数不同，截图基线要跟着 `--update-baseline`。

## 截图基线

- 第一次跑某个 `shot` 时直接存为基线（`out/baseline/<场景>/<分辨率>/<名字>.png`），之后逐像素比。截图前会冻结动画与过渡、模拟「减少动态效果」、藏掉键盘焦点框（出现时机不稳定）、把鼠标挪到左上角，并等 400ms。
- 界面有意改动后：看一眼 `out/runs/<时间>/diffs/` 的差异图确认是预期的，再 `--update-baseline` 跑一遍。
- 截图里有真实时间等每次不同的东西，用 `mask` 藏掉；按钮有短暂防连点锁的，`settle` 加长。

## 写场景的经验

- 先按上面「控制场景增长」判断能不能并进已有场景；要新建时按「批次＋主题」命名（`b53a-discard.json`），`desc` 写覆盖的规则与来源（开发记录哪一节）。坏了先看 `summary.txt` 的失败步与 `fail/` 截图，多半是选择器要改，不用重写整条路线。
- 断言写「玩家能看到的结果」：数量变化、日志句、按钮可用与否、`inView`。只点不断言的场景会假绿。
- 写新场景时先用 `dump` 看页面上有哪些元素、哪些带 `data-pt`。

## 控制场景增长（2026-12-07 起，试玩代理写场景时必须照做）

场景库 61 个、三档全量约 12 分钟，每批还会加场景。写或改场景前先按下面顺序判断，做法写进报告：

1. **先找能并进去的已有场景**：`grep -l` 本批改动涉及的功能词／Q 号／`data-pt`，看 `scenarios/` 里有没有**同一功能、同一起点存档（或同一开局）**的场景。有就在它里面加一段步骤（`{"note": "Bxx Qnnn：…"}` 开头），不新建文件。只有局面和功能都不同（起点存档不同、且测的不是同一块界面／规则）才新建 `<批次号小写>-<主题>.json`。
2. **同一批的几个小场景共用开局**：两个以上场景开头有相同的铺垫（读同一存档后同样的开发入口、拖放、点火、建造……超过约 5 步），就把铺垫做成存档：写 `fixtures/build/NN-名字.json`（顶层写 `"fixture": "起点存档"`，末尾 `{"use": "save-to-title"}`＋`{"saveFixture": "名字", "note": "局面说明"}`），只跑它：`node tools/playtest/run.mjs tools/playtest/fixtures/build/NN-名字.json --jobs 1 --sizes 1280x720 --write-fixtures`（**用要推送的那个基准包跑**，存档版本跟着包走），再让各场景 `"fixture": "名字"` 或中途 `{"loadSave": "名字"}`。开局相同、各自只有几步断言的场景直接合并成一个。
3. **被新规则取代的旧断言就地改**：旧场景里与新规则冲突的步骤，在原处改成新期望（label 写依据的 Q 号），不另起一个场景、也不把旧的留着注释掉。整个场景都被取代时删掉旧场景文件，开发记录写明「删除 xxx.json，由 yyy.json 第 n 段取代（Qnnn）」。
4. **文件头写清覆盖范围**：`desc` 里列出本场景覆盖的规则（Q 号、策划案条款或开发记录小节），合并或追加段落时同步补上。以后判断能不能合并、某条规则改了要动哪个场景，就靠这一行。
5. **单场景用时上限**：三档合计 **150 秒**以内（全量并发 8 下 `results.json` 里该场景三个任务 `ms` 之和；约单档 50 秒）。超了先把重复铺垫拆成存档（第 2 条），再去掉不必要的固定 `wait` 数字（改成等元素出现／消失），还超就按局面拆成两个场景。2026-12-07 时超过的 13 个（b57b-sites、bm12-minor、b66-cook-one-pot、b60a-retreat、b60a-page-return、bm13-drink-fill、b60-progress-mask、b56-水量100毫升、b35a2a-fuel-stock、b68-help-pages、b59b-pot-recipe、b66-cook-one、b59b-roast-freeze）是存量，动到它们时顺手按这条收。
6. **不和游戏时钟赛跑**：在一次行动的进度浮窗期间做的检查，一段只放几步（慢速下 4 小时睡眠只撑约 17 秒，拖拽、截图一步就要 2—7 秒），段末加一步 `{"expect": "pt=cprog-float"}` 确认行动还没结束，再点浮窗里的「跳过动画」结束本段；检查多就分几段、每段新开一次行动（例：`b60-progress-mask` 睡眠段）。行动多出来的游戏时间会改变后面局面（夜里、对白）时，读回存档再接着做。
7. **断言只增不减**：合并、拆段、改存档开局时，原有每条 `expect`／`expectText`／`expectNoText`／`eval`／`shot` 都要留着（可以挪位置），报告里给前后断言步数对照。

## 2026-11-19 调整

- `serve.mjs start` 不写端口时，5199 被别的程序（或另一份包）占着会自动换下一个空闲端口并打印实际地址；以前只看“能访问”就说已在运行，可能拿别的包去试。服务响应带 `X-Survival-Root` 头，用来认出是不是同一目录。
- `expectText`／`expectNoText`／`expect … text` 只认玩家看得见的文字：`.sr-only` 这类只给读屏、渲染成 ≤1px 的文字不算。
- `shot` 的 `mask` 截图后按 `data-pt-masked` 标记恢复被隐藏的元素。

## 2026-12-06 调整

- `--jobs` 默认从 3 改成 8（用户定；实测见 `doc/开发记录/试玩场景库试点.md` 第 11 节）。
- 加 `--quick` 快速档（见上「快速档与三档全量」）；摘要第一行多写了并发数。
