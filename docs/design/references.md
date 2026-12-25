# 岚桥 · 网络参考与灵感（references）

> 2026-12-25 首次网络搜集（multi_search：exa / bing / anysearch）。外部内容仅作设计参考，不直接搬运受版权保护的图/文案；可商用素材以项目自有图片（`userweb/assets/anime-*.jpg`、站酷快乐体）为准。

## 1. 风格谱系：Kawaii / 可爱系 UI

| 来源 | 要点 | 我们怎么用 |
|---|---|---|
| [Kawaii | Aesthetics Wiki](https://aesthetics.fandom.com/wiki/Kawaii) | 「かわいい」是日本审美概念：柔和、幼态、治愈、圆润，用角色与表情传达温度 | 坚持圆角 + 角色（过桥小云 / 幽幽 / 二次元头像）+ 腮红等表情细节 |
| [Kawaii culture · Britannica](https://www.britannica.com/topic/kawaii-culture) | 可爱文化强调亲和、无攻击性；从 1970 年代圆体手写（丸文字）兴起 | 标题用站酷快乐体（圆润手写感），正文用微软雅黑保证可读 |
| [Kawaii / Cute · UI Lingo](https://uilingo.dev/styles/kawaii-cute/)（搜索摘要） | 关键词：`Kawaii UI, Cute UI, Mochi style, Sanrio-ish, Pastel candy colours, everything round, little mascot faces, die-cut stickers — UI that smiles back` | 设计词表：pastel candy 配色、全圆角、mascot、die-cut 白边贴纸、UI 会回笑 |
| [Kawaii UI Design · Skills UI](https://skillsui.app/blog/kawaii-ui-design)（搜索摘要） | 可爱系 UI 不显不专业的要点：**柔和的粉彩配色、大圆角、友好字体、轻柔动效、1–2 个吉祥物** | 一枚主角色（头像球）+ 点缀角色（幽幽/小云）；动效轻软、时长 150–300ms |

## 2. 手账 / 贴纸词库来源

- [手紙社 · ひとマスはんこ「おつかれさま」](https://tegamisha.com/c/name_and_maker/line-na/nicorecipe/tegm1016)：手帐圈印章常用「おつかれさま」这类温柔慰劳词 → 收入词库
- [Creema · 「がんばったね」スタンプ](https://www.creema.jp/item/20397557/detail)（文具女子博先行販売）：不只是「加油」，更流行「がんばったね（已经做得很棒了）」这种**肯定式**短语 → 空状态/成功提示优先用肯定句
- [LINE スタンプ：基本あいさつセット](https://www.pinterest.com/pin/851954454523989327/)（搜索摘要）：高频日常词 `おはよう / おやすみ / おつかれさま / ありがとう / OK` → 加入贴纸短语与提示语候选

**新增可用短语（已写入 lexicon.md）**：おつかれさま ♡ ／ がんばったね！／ おはよう ♪ ／ おやすみなさい ★ ／ ありがとう ♪ ／ えらいね！／ ほめほめ ✦ ／ ゆっくりで大丈夫

## 3. 动效参考（经验值）

- 页面切换：**200–300ms**、`ease-out-cubic` / `cubic-bezier(0.22, 1, 0.36, 1)`，位移动画 24–48px；过长会显拖沓、过短显硬切 → 客户端采用 **260ms / 48px** 滑入 + 星点拖尾
- 悬停/按钮：150–220ms，轻微上浮或变亮；弹跳感用 `cubic-bezier(.34,1.56,.64,1)`
- 常驻循环（漂浮/轮播）：3–6s 周期，幅度小（3–6px / 1.04–1.1 倍），不抢注意力

## 4. 后续可补充方向

- 在 Pinterest / Dribbble 搜：`kawaii junk journal UI`、`anime scrapbook app`、`cute pastel dashboard`、`die-cut sticker UI`
- 免费可商用插画/图标来源（需逐个核对授权）：Irasutoya（免费素材，规则较细）、OpenMoji（CC BY-SA）、Twemoji（CC-BY 4.0）；**项目当前以自有二次元图为主，不引入外部受版权素材直接入库**
- 若要扩充背景图：优先用可商用/自绘/已授权二次元素材，命名 `anime-bgNN.jpg` 放 `userweb/assets/`，客户端通过嵌入资源引用
