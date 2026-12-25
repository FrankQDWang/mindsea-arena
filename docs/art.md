# 美术约定

模型由 `ArtSource/` 的 Blender 脚本生成，导出为 FBX 放进 `Assets/Art/Models/`。风格是简洁的低多边形，已认可。

改完模型后，用 `ArtSource/preview.py` 按游戏镜头的角度出一张合成图检查效果，命令写在文件开头。

客户端按文件名、动作名和材质名引用，改名前先约定：

| 文件 | 约定 |
| --- | --- |
| `Cultivator.fbx` | 高约 1.8 米，原点在脚底，Unity 中面朝 +Z。动作：`Idle` `Fly` `FlyBack` `FlyLeft` `FlyRight`（循环），`Cast`（出剑）`Spell`（施法）`Talisman`（甩符）`Hit` `Defeat`（单次），`Raise`（剑悬在头顶时举手）`Draw`（剑藏在身后时收肘）只驱动手臂，由动画控制器的 `Arms` 层叠在飞行动作上。`Robe` 材质用来区分双方颜色，手部骨骼为 `hand_l` `hand_r` |
| `ElderCultivator.fbx` | 第二位修士：白发、长须、高冠、云肩。骨骼、`Robe` 材质和原点与 `Cultivator.fbx` 完全相同，自身不带动作，直接用 `Cultivator.fbx` 的动作和同一个动画控制器。由 `cultivator.py` 加参数 `elder` 生成 |
| `LightSword.fbx` `HeavySword.fbx` | 剑尖朝 +Z，原点在重心。场景里没有可供金属反射的东西，剑身金属度要低，否则会发黑 |
| `Stage.fbx` | 台面 y = 0，半径 18 米。8 根石柱的位置、半径和高度必须与 mindsea-core 的 `Laws.Draft02` 一致，否则会撞到看不见的东西。柱身半径不超过 0.6 米。松树、石灯等高出台面的东西，放在修士能到达的 36 米见方范围之外 |
| `Peaks.fbx` | 只作远景 |
| `Talisman.fbx` | 符纸，宽 9 厘米、高 24 厘米，直立，正面朝 +Z，用 `TalismanPaper` 贴图 |
| `SpellSwirl.fbx` | 绕灵团的三条灵气带，按半径 1 米制作，使用时缩放到灵团半径 |

以上朝向、尺寸、石柱位置和动作循环都已在 Unity 6000.7.1f1 里核对过。两点注意：

- 除 `Cultivator` 外，FBX 的根节点自带 -90° 的 X 旋转。摆放模型时放在一个空物体下面，转动空物体，不要直接覆盖模型自己的旋转。
- 模型的材质按导入时的渲染管线生成。先设好 URP 再导入；如果材质变成了 `Standard`，再刷新一次资源即可。

## 怎样看懂对手的剑

`StrikeWatch.cs` 只看世界状态判断每把剑在做什么，所以新创造的招式也适用。它不影响规则。

| 状态 | 画面 |
|---|---|
| 蓄势：在头顶或身后停着 | 灵气汇入剑身，修士举手或收肘 |
| 追击：快速飞向对手 | 出剑时一闪、一声、一个手势，拖尾又宽又亮 |
| 收回：飞回主人身边 | 剑柄朝前退回，拖尾又细又淡 |

亲自上场时，`ThreatView.cs` 还会标出对手的剑和法术：在画面里的用光圈套住，越近收得越小；在画面外的用准星周围的箭头指出方向，越近越大。下方的箭头表示来自身后。

灵脉的罩子保持浅白，只有地面的圆环和罩子底边用占领方的颜色，否则同色的剑会被罩子盖住。

![来剑提示和三种剑势](images/strikes.jpg)

## 可选外观

创造出来的兵器、法术和符咒可以各选一种外观。清单和写法在 `Assets/Art/Resources/Looks/Looks.txt`，创作 Agent 从里面挑名字。

- 预制体在 `Assets/Art/Resources/Looks/<类别>/<外观名>.prefab`，类别是 `light` `heavy` `spell-body` `spell-cast` `spell-burst` `talisman`，由 `Assets/Art/Editor/LookBuilder.cs` 生成。加新外观时，`LookBuilder.cs` 和 `Looks.txt` 一起改。
- 外观只改变形状，长度和默认的一样，因为规则里的碰撞半径不变。颜色一律来自客户端染色，用来分清双方。
- 兵器外观只有剑身，`SwordTrail` 和 `SwordGlow` 由客户端照常挂上。法术和符咒的用法与同类默认特效相同。
- `掌` 有正反面，灵团要朝飞行方向转动。
- 剑的模型由 `ArtSource/swords.py` 生成，新外观放在 `Assets/Art/Models/Looks/`。

![十一种兵器外观](images/looks-swords.png)
![六种法术和五种符咒外观](images/looks-spells.png)

## 特效

贴图由 `ArtSource/effects.py` 生成，放在 `Assets/Art/Effects/Textures/`。除 `TalismanPaper` 外都是白色加透明通道，由游戏染成双方的灵力颜色。

| 贴图 | 用途 |
| --- | --- |
| `SwordTrail` | 飞剑拖尾，左端是剑，右端是尾 |
| `Spark` `Glow` | 撞击火花、光点、灵团核心 |
| `ThreatArrow` `ThreatRing` | 屏幕上的来剑箭头（朝上）和光圈，白色带深色边，由客户端染色 |
| `Shockwave` | 灵团炸开的冲击波 |
| `SpellCircle` | 凝聚法术时的法阵 |
| `TalismanPaper` `TalismanInk` | 符纸，以及触发时单独发光的符文 |
| `Mist` | 雾气，2 × 2 共四种 |
| `Flame` `Bolt` | 火舌和闪电，2 × 2 共四种 |
| `Swoosh` `Frost` `Palm` | 风团、冰晶、手掌 |
| `Soft` | 没有亮心的柔光，几个排在一起能连成一片 |

预制体放在 `Assets/Art/Effects/`，由 `Assets/Art/Editor/EffectBuilder.cs` 生成。要改效果就改这个脚本，再运行菜单 `MindSea/Rebuild Effects`。客户端按碰撞和事件数据触发：

| 预制体 | 何时用 | 用法 |
| --- | --- | --- |
| `SwordTrail` | 飞剑飞行 | 挂在飞剑下，设置 `startColor` 和透明的 `endColor` |
| `SwordGlow` | 常驻在每把飞剑上 | 挂在飞剑下，染成所属一方的灵力颜色，让静止的飞剑在远处也看得清 |
| `Sparks` | 飞剑碰撞 | +Z 朝撞击法线 |
| `SpellBody` | 灵团存在期间 | 按半径 1 米制作，缩放到灵团半径，跟随灵团 |
| `SwordGather` | 剑悬在头顶或身后蓄势 | 挂在飞剑下，用发射模块的开关控制 |
| `Launch` | 每次出剑的瞬间 | +Z 朝剑的去向 |
| `SpellCast` | 凝聚法术 | +Z 朝施法方向 |
| `SpellBurst` | 灵团炸开 | 按 3 米范围制作 |
| `TalismanTrigger` | 触发符箓 | +Z 朝推力方向 |
| `Mist` | 常驻 | 放在舞台原点 |

染色时设置每个粒子系统的 `main.startColor`。名字以 `Fixed` 开头的保持自己的颜色，不要染。除 `SwordTrail`、`SwordGlow`、`SwordGather`、`SpellBody` 和 `Mist` 外都只播放一次，播完由客户端回收。

![特效在 Unity 里的画面](images/effects-preview.png)
