# mindsea-arena

MindSea Arena（识海·演法场）：一款 3D 实时斗法游戏。没有预设招式，玩家借助 Agent 自创功法，再带进演法场对战。

使用 Unity 6.7 LTS 开发，规则由 [mindsea-core](https://github.com/FrankQDWang/mindsea-core) 裁定。

## 现状

可以亲自上场对战 Agent，也可以看两个 Agent 对战。兵器、功法、法术和符咒都已接入。

![两个 Agent 对战结束时的游戏画面](docs/images/duel.jpg)

- [架构与第一版范围](docs/architecture.md)

## 运行

用 Unity 6000.7.1f1 打开本目录，打开 `Assets/Scenes/Arena.unity`，点播放。菜单 `MindSea` 里可以重建场景、批量跑配置对战。命令行打包 Mac 版到 `Builds/MindSea.app`：

```sh
Unity -batchmode -quit -projectPath . -executeMethod Mindsea.Game.Editor.SceneBuilder.BuildMac
```

把 [mindsea-forge](https://github.com/FrankQDWang/mindsea-forge/releases) 对应系统的发布包解开成本目录下的 `Forge/`（不进 git），打包时会带进游戏，备战界面就会出现“用我的 Agent 创造新招式”。玩家点了并确认，才会把它放进 `~/MindSea/`。

## 配置

开打前可以把不同配置里的兵器、功法、法术和符咒拆开混搭，双方都行，只要不超过神识上限，两张符也不贴在同一件兵器上。对手可以是 Agent（三档难度）、只躲不还手的陪练，或者木桩。

![战前配装界面](docs/images/setup.jpg)

一个文件夹就是一套配置，文件格式见 [mindsea-core 的接口说明](https://github.com/FrankQDWang/mindsea-core/blob/main/docs/interface.md)。游戏从两处读取，每次回到配装界面都会重新读，不用重新打包：

- `Assets/StreamingAssets/Loadouts/`：随游戏附带的。
- `~/MindSea/Loadouts/`：你和 Agent 自己写的。同名时用这里的。

每个文件的第一行注释会显示成它的说明。可以只放一部分文件，例如只有一个 `spell.mind`，这时它只作为零件供搭配。兵器要听从出手键（`held`），否则难度设置对它不起作用；给人用的功法要读 `stick`，否则移动键会失效。

场景由 `Assets/Scripts/Editor/SceneBuilder.cs` 生成，要改场景就改这个脚本。

## 按键

所有招式共用同一组键，按下去发生什么由招式决定：

| 键 | 作用 |
| --- | --- |
| WASD、空格、Shift | 移动、上升、下降。自带的招式在你松手时会自己走位。不用一直左右走：程序对打里，每套招式一直横移都比松手或往灵脉靠输得多 |
| 鼠标 | 瞄准。锁定时镜头跟着对手，鼠标只负责打提前量 |
| 左键、右键，或 J、K | 出手、变招（功法里的 `held` 和 `alt`），只传给选中的兵器。点一下算按住 0.8 秒，触控板轻点也能完整出一剑 |
| 1、2 | 选兵器。没选中的那把照松开按键时行动 |
| E | 施法 |
| Esc | 暂停，看按键说明，换配置或退出 |

开打前和暂停时会列出每个键在这套招式里的作用，打的时候屏幕下方显示当前兵器的。文字来自 `.mind` 文件的注释，跟着部件走，混搭也不会错：

```
# 轻剑：自己追着对手刺，不用瞄准          首行是简介
# 左键：点一下刺一剑，按住就接着刺
# 松开：这一下刺完，再停到头顶
# 右键：来剑时去把它撞开
```

固定的开头有 `左键` `右键` `松开` `移动` `施法` `自动`，一行一件事，不超过 20 个字，写玩家看得到的效果。

### 操作卡

配置文件夹里可以放一个 `card.txt`，每行“名称：内容”，由创造工具写好并核对。游戏在开战前的说明页最上方显示五行：平时、选择、时机、错过、实测，其余的行不显示。只在整套没拆开时显示。“实测”是程序对打的胜率，不是真人的。

## 右键试炼

备战界面上方的“右键试炼”是三局短战，只练一件事：右键什么时候松开。移动、瞄准和左键都由固定的指令完成，按住右键（或 K）就开始，默认半速。

- 准星下方有两个标记，左边是你按没按，右边是功法正在做什么：听你的在后退，还是有剑飞来、先躲了再说。后者是把同一时刻的功法按与不按各算一遍得来的，不是猜的。
- 打完会用别的松手时间把同一局重打几十遍，用一两句话说明这次按键改变了什么。结论只对这一局成立。
- 三局的起点都是试出来的：一次不按会输，一直不松也会输。规则一改就要重新核对，用菜单 MindSea/Check Drill。
- 双方带同一套招式，都从 40 血开始，好让一局不超过十秒。招式和对手的判断方式取自 0.3e 研究，放在 `Assets/StreamingAssets/Drill`，不出现在配置列表里。

## 让自己的 Agent 上场

备战界面里，“我方”和“对手”都可以选“你的 Agent”，由你自己的 Codex、Claude Code、Antigravity 等来操纵人物。它每隔几秒看一次战况、下一道战术，细节由功法执行。用你的 Agent 打开 `~/MindSea`，对它说“上场打一场”就行。不需要 API key，只有本机能连。详见 [让自己的 Agent 上场](docs/agent-play.md)。

## 战斗中的提示

准星下方一行字说明手上的情况：带两把兵器时，下面有白线的那把正听你指挥；左右键亮着就是还在生效，白条是这次轻点剩下的时间。再往右是手上这把剑在做什么：待命、蓄势、逼近、飞离还是回来。最右边是谁在带你走，和试炼同一套颜色：米色是你，青色是功法，橙色是功法在躲剑。名字带“自动”的兵器不听左右键，自己会动，也选不中它。

对手的剑：红圈收拢是正在逼近；圈变白、散开，是被弹开或打空了，正在离开。看不见的剑由准星周围的箭头指方向，同样只有危险的才用对手的颜色。

换兵器时，上一把没用完的轻点作废，一直按住的键会带到下一把。兵器离你超过 24 米会失去控制，只能靠惯性飞，这时会提示“剑已失控，太远了”，靠近它就恢复。灵力不够出剑，或者见底了推不动剑，也会说明。按 E 没放出法术时会说明原因，符触发时会说还剩几次。

## 灵脉

台中央有一团灵脉，球心离地 2.5 米，半径 4 米。独自待在里面就计时，双方都在里面时谁都不计时，离开后已有的时间保留。累计 90 秒直接获胜，不看血量。规则由 mindsea-core 决定，客户端只负责显示：

- 地面圆环的颜色是正占着的一方，没人时是青绿色，争夺时发白。地上两圈弧线是双方的进度，屏幕上方有同样的进度条和秒数。
- 一方占住时响一声，我方上行、对手下行。任何一方累计满 60 秒时有两声警钟。
- 看不见灵脉时，屏幕边缘会有箭头指向它。

功法里用 `vein`（从自己指向灵脉中心的向量）去占。自带的“守脉”就是这种打法。

## 声音

音效由 `SoundSource/sounds.py` 合成，改动后重新运行 `python3 SoundSource/sounds.py Assets/Sound`（需要 numpy）。游戏里按 M 静音。

## 战斗记录

每场打完的对战（训练除外）存成 `~/MindSea/Battles/<时间 我方 对 对手>/`，在配装界面点“战斗记录”可以重放：

| 文件 | 内容 |
| --- | --- |
| `battle.json` | 谁胜、伤害来源、受伤时刻、擦过次数、符咒触发时刻、灵力状况，以及每个零件来自哪套配置的哪个文件。`Picture` 是画面流畅度，单位毫秒，`Slow` 表示一百帧里只有一帧比它慢。字段名与 mindsea-core 的 `duel --json` 相同 |
| `trace.csv` | 每 0.1 秒一行的位置、速度、生命和灵力，列与 `duel --trace` 相同 |
| `a/` `b/` | 双方当时用的功法原文 |
| `events.csv` | 按时间记下按了什么、实际生效了什么、结果如何，见下。以前的记录没有这个文件，照样能重放 |
| `inputs.csv` | 每一步的按键，供游戏内重放 |
| `keys.csv` | 真人每一次按右键换来了什么，见下。没按过右键就只有表头 |

`events.csv` 每行是 `t,side,event,what,amount,left`，`side` 是这件事属于谁：

| event | 含义 |
| --- | --- |
| `press` `release` | 真人的手指按下、松开：`left` `right` `cast`。键盘 J、K 也算左右键 |
| `on` `off` `focus` | 功法实际收到的 `held`、`alt` 和选中的兵器。轻点会比手指多算一会儿 |
| `cast` `refused` `burst` | 法术放出、没放出和原因、炸开 |
| `steer` | 谁在带人物走：`own` 按键，`auto` 功法，`dodge` 功法在避让，`still` 没动。由指令推算，变化要持续 0.1 秒才记 |
| `launch` | 兵器开始冲向对手。由速度和方向推算，不是规则里的事件 |
| `key` | 右键此刻的状况。对战里：`heard` 收到但没改变什么，`striking` 同样没改变什么，而且剑还在刺，`acting` 剑或人因为它换了动作，`off` 没按。试炼里：`heard` 会改变身法，`covered` 本来会，但功法正忙着躲来剑，`idle` 按不按都一样 |
| `clash` | 真人手上的剑碰到了对手的剑，`what` 是第几件兵器 |
| `lost` `regained` | 兵器离主人超过 24 米，失去控制，或重新受控 |
| `talisman` | 哪张符触发，`left` 是剩余次数 |
| `hurt` | 被谁的哪件东西打伤，`amount` 是伤害，`left` 是剩余生命 |
| `vein` | 开始或不再独占灵脉 |
| `physics` | `jammed`：有东西被夹在中间，引擎直接了结了这次接触。`saturated`：这一步没有算完，不应该出现，请告诉 mindsea-core |

`keys.csv` 由游戏在打完后算出：把这一场从头重打一遍，只去掉这一次右键，比较按下后 1.5 秒。对手会照新的局面重新应对，外接 Agent 除外，它照原样出手。`heard_after` 是多少秒后剑或人开始不一样，`clash_after` 是多少秒后出现了不按就不会有的剑碰剑，空着表示没有。`life_saved` 是少挨的血，负数是多挨的，`extra_damage` 是对手多掉的血。它只说明这一次、这 1.5 秒，不说明胜负。

分析时以 `trace.csv` 为准。游戏外用 .NET 重新计算 `inputs.csv` 会因浮点舍入不同而逐渐偏离，实测 31 秒后双方位置和血量已经对不上。

## 模型

模型由 `ArtSource/` 里的 Blender 脚本生成，修改脚本后重新导出，不直接改 FBX：

```sh
Blender --background --python ArtSource/pilot.py -- Assets/Art/Models/Cultivator.fbx
Blender --background --python ArtSource/pilot.py -- Assets/Art/Models/ElderCultivator.fbx elder
Blender --background --factory-startup --python ArtSource/stage.py -- Assets/Art/Models
Blender --background --factory-startup --python ArtSource/weapons.py -- Assets/Art/Models
```
