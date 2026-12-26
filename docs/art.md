# 美术约定

画风照《艾尔登法环》和《只狼》的气质：偏写实、偏暗，低斜的夕阳、雾和逆光，旧石头旧布料，动作有重量。只学气质，不用它们的任何素材。

模型由 `ArtSource/` 的 Blender 脚本生成，导出为 FBX 放进 `Assets/Art/Models/`。

改完模型后，用 `ArtSource/preview.py` 按游戏镜头的角度出一张合成图检查效果，命令写在文件开头。

客户端按文件名、动作名和材质名引用，改名前先约定：

| 文件 | 约定 |
| --- | --- |
| `Cultivator.fbx` | 高约 1.8 米，原点在脚底，Unity 中面朝 +Z。动作：`Idle` `Fly` `FlyBack` `FlyLeft` `FlyRight`（循环），`Cast` `Sweep` `Lift` `Chop` `Whirl`（出剑）`Spell`（施法）`Talisman`（甩符）`Hit` `HitRight`（受击）`Defeat`（被打倒，还在空中）`Down`（落地躺倒），`Raise`（剑悬在头顶时举手）`Draw`（剑藏在身后时收肘）。`Robe` 材质用来区分双方颜色，手部骨骼为 `hand_l` `hand_r` |
| `HeHun.fbx` `MoWengui.fbx` `JianXiu.fbx` `ShuangNiang.fbx` `ShiGan.fbx` | 贺浑、莫问归、剑修（西方面孔）、霜娘、石敢。衣服保持自己的颜色，不染阵营颜色，双方靠轮廓光区分。动作和骨骼名同上，另有 5 个表情（`blink` `glare` `strain` `pain` `grin`）和第二套 UV `Cloth`（见“布料的波动”） |
| `ElderCultivator.fbx` | 第二位修士：白须、发冠、毛领斗篷。身材不同，所以自带一套同名动作和自己的动画控制器，另有 `cape_*` 骨骼。其余约定同上 |
| `LightSword.fbx` `HeavySword.fbx` | 剑尖朝 +Z，原点在重心。场景里没有可供金属反射的东西，剑身金属度要低，否则会发黑 |
| `Stage.fbx` | 台面 y = 0，半径 18 米。8 根石柱的位置、半径和高度必须与 mindsea-core 的 `Laws.Draft02` 一致，否则会撞到看不见的东西。柱身半径不超过 0.6 米。松树、石灯等高出台面的东西，放在修士能到达的 36 米见方范围之外 |
| `Peaks.fbx` | 只作远景 |
| `Talisman.fbx` | 符纸，宽 9 厘米、高 24 厘米，直立，正面朝 +Z，用 `TalismanPaper` 贴图 |
| `SpellSwirl.fbx` | 绕灵团的三条灵气带，按半径 1 米制作，使用时缩放到灵团半径 |

以上朝向、尺寸、石柱位置和动作循环都已在 Unity 6000.7.1f1 里核对过。两点注意：

- 除 `Cultivator` 外，FBX 的根节点自带 -90° 的 X 旋转。摆放模型时放在一个空物体下面，转动空物体，不要直接覆盖模型自己的旋转。
- 模型的材质按导入时的渲染管线生成。先设好 URP 再导入；如果材质变成了 `Standard`，再刷新一次资源即可。

## 光线、空气和表面

都在 `Assets/Scripts/Editor/ArenaLook.cs` 里定，由 `SceneBuilder` 调用，重建场景后生效。

- 石头、树皮、泥土不用 UV。`Surface.shader` 从三个方向贴实拍贴图，按模型的材质名（`Stone` `Rock` `Bark` 等）选贴图和颜色，表在 `Skins` 里。顶点颜色的红色是每块石头的编号，让相邻的石板深浅不同。
- 天空是一张实拍照片，`Air.hlsl` 统一调色。照片里的太阳永远对准场景里的 `Sun`，雾的颜色也从同一张照片取，所以改阳光方向只需转 `Sun`。
- 备战页上太阳在人背后，所以 `PilotView.Lit` 给人物加一盏只照人的灯，从镜头左上方来。打斗时关掉。
- `Haze.shader` 在实心物体之后、透明物体之前画雾和光柱，因此剑光、光圈和提示不会被雾盖住。改暗画面时要保持这个顺序。
- 太阳周围的天空压在纯白以下，因为血条和文字会叠在上面。
- 脸：脸型是 `pilot_body.py` 里的 `YOUNG_FACE` 和 `OLD_FACE`（MakeHuman 自带的形状，CC0）。皮肤、眉毛、嘴唇、发际线和皱纹由 `pilot_face.py` 画成 `Face.jpg`、`ElderFace.jpg`（颜色）和同名 `Mask.jpg`（高低）。运行 `pilot.py` 时加 `skin=Assets/Art/Surfaces` 才会重画。
- 火和风不用贴图：火是 `Fire.shader` 画的燃烧气团，风是 `Gale.shader` 画在旋转风带上的气流，风带的形状由 `LookBuilder.cs` 的 `Bands` 生成。
- 重做台子和远山：`blender --background --factory-startup --python ArtSource/stage.py -- Assets/Art/Models`。松针、草和落叶的贴图由 `ArtSource/leaves.py` 画。
- 远山由 `stage.py` 的 `column` 和 `peak` 生成：一座山是一簇竖直裂开的石柱，中间高、外圈低，按岩层一级级收窄，顶端斜着断开。云海以下不建细节。山脚的薄雾在 `Haze.shader` 里，只在台面以下变浓。

在 M4 上按 2560 × 1600 逐帧渲染空场景约 10 到 12 毫秒。

![现在的场景](images/arena.jpg)

## 人物

`ArtSource/pilot.py` 从头生成两位修士，需要 Blender 插件 MPFB（所以运行时不要加 `--factory-startup`）：

- `pilot_body.py`：用 MakeHuman 的标准人体捏出青年和老者，摆好手势，取得骨骼权重。
- `pilot_clothes.py`：衣服先裁成平整的布片，再由 Blender 的布料模拟垂到身上，褶皱都是算出来的。加 `cache=<目录>` 后，没改过的衣片不会重算；第一次每人约四分钟。
- `pilot_motion.py`：全部动作片段。两人共用同一套姿势。
- `pilot_textures.py`：把实拍布纹去掉颜色，画出发丝和回纹镶边。

材质都用 `Pilot.shader`，按材质名在 `ArenaLook.cs` 的 `Garments` 里定。模型带以米为单位的 UV，顶点颜色红色是褶皱深浅，绿色是到破损边缘的距离，衣摆的破口由它算出。

`_Rim` 是带阵营颜色的轮廓光，十几米外更强，让人在暗色山影前也能一眼找到对手。改暗画面时不要去掉它。

贺浑、莫问归、剑修、霜娘和石敢不走这条路：先有一张定稿的设定图，再把 MakeHuman 的头和身体一步步贴合到图上，皮肤和衣服的颜色从图里读出来，去掉一部分画里的光，头发沿着画里的发丝排成细条。做他们的脚本还没整理进 `ArtSource/`，所以现在不能从仓库重新生成，只能直接用模型和贴图。

站在两边的人在备战页选，点人名就换下一个；默认是名单里的前两位。拍片时用 `-first <模型名> -second <模型名>` 指定。近看脸和表情用 `Portraits.Run`，参数写在文件开头。加新人物时要改两处：`People.cs` 的名单加一行，`ArenaLook.cs` 的 `Garments` 加衣料，然后重建场景。贴图本身有破洞的布（霜娘的面纱）用带透明的 png，并在 `Garments` 里设 `holes`。每个人存成 `Assets/Generated/People` 里的一个预制体。

![贺浑、莫问归、剑修、霜娘和石敢](images/people.jpg)

石敢的头发本身不投影：细条投在额头上会成一排黑块。模型里另有一层贴着头发的外壳，材质名以 `Shade` 结尾，画面上看不见，只负责投影。

### 素材来源

| 文件 | 来源 | 授权 |
| --- | --- | --- |
| `Surfaces/Boulder*` | Poly Haven `rock_boulder_dry` | CC0 |
| `Surfaces/Cliff*` | Poly Haven `rock_face_03` | CC0 |
| `Surfaces/DarkRock*` | Poly Haven `lichen_rock` | CC0 |
| `Surfaces/Litter*` | Poly Haven `forest_leaves_02` | CC0 |
| `Surfaces/Bark*` | Poly Haven `sakura_bark` | CC0 |
| `Surfaces/Linen*` | Poly Haven `rough_linen` | CC0 |
| `Surfaces/Wool*` | Poly Haven `poly_wool_herringbone` | CC0 |
| `Surfaces/Silk*` | Poly Haven `crepe_satin` | CC0 |
| `Surfaces/Leather*` | Poly Haven `fabric_leather_01` | CC0 |
| `ArtSource/motion/borrowed.json` | Quaternius `Universal Animation Library`（Standard） | CC0 |
| 两位修士的身体（在 `Cultivator.fbx` `ElderCultivator.fbx` 里） | MakeHuman 标准人体，经 MPFB 插件导出 | CC0 |
| 贺浑、莫问归、剑修、霜娘、石敢的头、身体和骨骼（在各自的 FBX 里） | 以 MakeHuman 标准人体为底，按本项目的设定图改形 | 底模 CC0 |
| `Surfaces/HeHunHand*` `ShiHand*` | MakeHuman 皮肤 `middleage_asian_male`，只取手，重新调色 | CC0 |
| `Surfaces/MoHand*` `JianHand*` `ShuangHand*` | MakeHuman 皮肤 `old_eurasian_male`（onlytheghosts），只取手，重新调色 | CC0 |
| 其余 `Surfaces/HeHun*` `Mo*` `Jian*` `Shuang*` `Shi*` | 从本项目的设定图读出，没画到的皮肤用上面两种 MakeHuman 皮肤补，霜娘用 `old_asian_female` | 补的部分 CC0 |
| `Surfaces/Sky.hdr` | Poly Haven `scythian_tombs_puresky` | CC0 |

其余贴图和模型都是自己用脚本做的。

## 动作

动画片段只给出姿势，重量由 `PilotView.cs` 加上：

- 飞行是五个姿势按速度混合，起飞时身体往前倾，急停时往后仰，再摆回来一次。
- 动画控制器有三层：全身是飞行；`Torso` 盖住腰以上，用于出剑、施法、甩符、受击和蓄势；`Legs` 只在出剑、施法和受击的瞬间接管双腿。所以这些片段不动胯部。
- 飞行时身体按速度保持倾斜，加速时再压低，急停时后仰；没人能在空中静止，所以一直有很轻的晃动。
- 胯先转向飞行方向，腰背把它转回来，肩膀和手始终对着对手。
- 腿和手臂有重量，会落在身体后面。
- 自己的剑在外面时，右手跟着剑走（`Guide`，由 `Battle.cs` 每帧告知剑的位置）。
- 被击败时人倒下，他的剑由 `WeaponView.Drop` 落到台上；倒在台边的人会往里挪一点，避开石头。
- 连续出剑轮流用刺、横扫、上撩、下劈和旋身。片段里腰先动，肩、肘、手依次晚一点跟上（`pilot_motion.py` 的 `LAG`）。旋身的转圈由 `PilotView` 转整个模型。
- 出剑时画面里的人会往前冲一点再弹回，规则里的位置不变。
- 膝盖抬起来会把衣摆顶开，由 `Tail.Clear` 计算，所以腿可以放心做大动作。
- 被打倒的人在画面里顺着最后一击的方向落到台面上躺倒；在台外就落进云海。这时胜负已定，不影响规则。
- `Sweep` `Defeat` `Down` 来自动作库，由 `ArtSource/borrow_motion.py` 转到自己的骨骼上，存在 `ArtSource/motion/borrowed.json`。
- 衣摆、袖子和头发的骨骼各有惯性，由 `Tail` 计算。新人物要沿用这些骨骼名：`skirt_0a` 到 `skirt_7c`、`sleeve_l` `sleeve_l2`、`hair_1` 到 `hair_3`、`cape_l_1` 到 `cape_r_3`。
- 两次出招之间不许僵住：每隔一两秒换一个站姿（`Settle`，转肩、弯腰、侧身、抬另一只手），每次都换到相反的一边。膝盖只能稍微抬，抬高了会从袍子里穿出来。
- 站姿不会停死：目标一直在慢慢游走（`wander`）；各部位先后出发、快慢不同，腰先动，手最后（`StanceLate` `StanceStiff`）；换姿势时重心跟着移。
- 出剑和挨打之后会喘（`effort`），几秒后平复。出剑收尾直接进下一个站姿，不回到原来那个。
- 身体斜着飞时腰背往回弯约四成，双腿一前一后慢慢摆，免得整个人像一块板。
- 匀速平飞时也不定在一个斜度：每换一次站姿，就在“整个人扑出去”和“半站着滑行”之间换一次（`stance[7]`）。
- 蓄力时手指在空中画圈，越蓄越快，身体越绷越紧；剑停着不动时，指剑的手会放松。
- 被击中时躯干先被打得离开原位再弹回（`knock`，只在画面里），四肢晚一步甩开。闪光要小，不能盖住身体。
- 法阵只亮约三分之一秒，免得挡住对手和来剑。
- 被击中时画面里的人停顿最多 0.07 秒再跟上。规则和时间不停，也不改 `Time.timeScale`。
- `BattleCamera.Shake` 按距离减弱，只晃画面。
- 镜头贴近台边时，离镜头不到 4 米的树、石头和石柱会溶掉（`Way.hlsl`），柱脚留着。这会让每个像素变慢，所以只在玩家视角、镜头离台心超过 11.5 米时打开。

## 怎样看懂对手的剑

`StrikeWatch.cs` 只看世界状态判断每把剑在做什么，所以新创造的招式也适用。它不影响规则。

| 状态 | 画面 |
|---|---|
| 蓄势：在头顶或身后停着 | 灵气汇入剑身，修士举手或收肘 |
| 追击：快速飞向对手 | 出剑时一闪、一声、一个手势，拖尾又宽又亮 |
| 被磕开 | 拖尾断在原处，很快散掉，剑翻一圈 |
| 被护身的兵器挡下 | 挡的一方亮起一圈八卦龟甲光阵，约三分之一秒；两把剑在半空相碰只有火星和一圈波纹 |
| 收回：飞回主人身边 | 剑柄朝前退回，拖尾又细又淡 |
| 靠近对手、离开对手 | 靠近时拖尾是主人的颜色，亮而粗，风声变高；离开时拖尾发白、变短，风声变低 |
| 石块 | 飞行时翻滚，越快越急；裂缝在发力时发光 |

飞剑离镜头远了只剩几十个像素，所以 `SwordLight.cs` 另画三样东西。都只是画面，碰撞位置和大小不变：

- 剑形的光（`SwordLight.shader`）：离镜头 7 米起剑身逐渐放大，最多 2.6 倍；越远光越接管剑身，亮心、主人颜色的边、外面一圈暗边，所以亮天空前也看得清。被人或石柱挡住的部分淡淡透出来。石块这类圆的东西光只有四成，免得盖住石块本身。
- 地面光标（`SwordMark.shader`）：剑正下方的小圈，箭头是剑的朝向。只给玩家自己飞出去的剑和正在追击的剑画，由 `WeaponView.placed` 决定；剑低于约 1 米或在台子外面时也不画。
- 从光标往上的一段细线，越靠近剑越淡，用来看高度。

亲自上场时，`ThreatView.cs` 还会标出对手的剑和法术：在画面里的用光圈套住，越近收得越小；在画面外的用准星周围的箭头指出方向，越近越大。下方的箭头表示来自身后。

灵脉的罩子保持浅白，只有地面的圆环和罩子底边用占领方的颜色，否则同色的剑会被罩子盖住。

![远处的剑、逆光的剑、挡下来剑](images/strikes.jpg)

## 可选外观

创造出来的兵器、法术和符咒可以各选一种外观。清单和写法在 `Assets/Art/Resources/Looks/Looks.txt`，创作 Agent 从里面挑名字。

- 预制体在 `Assets/Art/Resources/Looks/<类别>/<外观名>.prefab`，类别是 `light` `heavy` `spell-body` `spell-cast` `spell-burst` `talisman`，由 `Assets/Art/Editor/LookBuilder.cs` 生成。加新外观时，`LookBuilder.cs` 和 `Looks.txt` 一起改。
- 外观只改变形状，长度和默认的一样，因为规则里的碰撞半径不变。颜色一律来自客户端染色，用来分清双方。
- 兵器外观只有剑身，`SwordTrail` 和 `SwordGlow` 由客户端照常挂上。法术和符咒的用法与同类默认特效相同。
- `掌` 有正反面，灵团要朝飞行方向转动。
- 剑的质感由 `Assets/Shaders/Blade.shader` 画：旧钢、铜、玉、冰映出天空，刻痕按所属一方的灵力颜色发光，出剑时最亮。每种材料的参数在 `ArenaLook.cs` 的 `Forged` 表里，按模型里的材料名对应。
- 剑的模型由 `ArtSource/swords.py` 生成，新外观放在 `Assets/Art/Models/Looks/`。

![十一种兵器外观](images/looks-swords.png)
六种法术和五种符咒的形状如下。这张图是换灵气画法之前拍的，颜色和光感以“特效”一节的图为准；掌、霜、雷后来又重做过。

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
| `Ward` | 挡下来剑时的八卦龟甲光阵 |
| `TalismanPaper` `TalismanInk` | 符纸，以及触发时单独发光的符文 |
| `Mist` | 雾气，2 × 2 共四种 |
| `Flame` `Bolt` | 火舌和闪电，2 × 2 共四种 |
| `Swoosh` `Frost` | 风团、雪花 |
| `Soft` | 没有亮心的柔光，几个排在一起能连成一片 |
| `Fallen` | 四种落叶，2 × 2 |
| `FieldFrost` `FieldPlates` `FieldSeals` | 场的冰花（四边可接）、展开的龟甲、八种阵图（4 × 2） |

掌和霜不用图片，用有厚度的模型：`Palm.fbx` 由 `ArtSource/palm.py` 照着修士的左手做出（需要 MPFB），`IceBurst.fbx` 由 `effects.py` 做出。它们用 `Assets/Shaders/Spirit.shader`：中间透、边缘亮，消失时被噪声撕碎。模型贴图坐标的高度决定从哪一头先碎。

粒子和拖尾都用 `Assets/Shaders/Qi.shader`：稀薄处颜色深，浓密处炽亮，边缘按空间里的噪声撕开，靠近地面时淡出。它既加亮又略微遮挡，所以在亮天空前仍看得见。每张贴图的参数在 `EffectBuilder.cs` 的 `Manner` 里。撞击、伤口、法术和飞剑带点光源，会照亮人和地面，渲染方式因此是 Forward+。

预制体放在 `Assets/Art/Effects/`，由 `Assets/Art/Editor/EffectBuilder.cs` 生成。要改效果就改这个脚本，再运行菜单 `MindSea/Rebuild Effects`。客户端按碰撞和事件数据触发：

| 预制体 | 何时用 | 用法 |
| --- | --- | --- |
| `SwordTrail` | 飞剑飞行 | 挂在飞剑下，设置 `startColor` 和透明的 `endColor` |
| `SwordGlow` | 常驻在每把飞剑上 | 挂在飞剑下，染成所属一方的灵力颜色，让静止的飞剑在远处也看得清；近处静止时光晕收紧 |
| `Sparks` | 飞剑碰撞 | +Z 朝撞击法线 |
| `Ward` `Clash` | 兵器挡下兵器或法术 | 在 `Assets/Art/Resources/Clashes/`，由 `Effects.Parry` 挑选：离主人 3.4 米以内算护身，用 `Ward`，+Z 朝来剑；否则用 `Clash` |
| `Wound` | 剑刺中人 | +Z 朝剑的去向 |
| `SpellBody` | 灵团存在期间 | 按半径 1 米制作，缩放到灵团半径，跟随灵团 |
| `SwordGather` | 剑悬在头顶或身后蓄势 | 挂在飞剑下，用发射模块的开关控制 |
| `Launch` | 每次出剑的瞬间 | +Z 朝剑的去向 |
| `SpellCast` | 凝聚法术 | +Z 朝施法方向 |
| `SpellBurst` | 灵团炸开 | 按 3 米范围制作 |
| `TalismanTrigger` | 触发符箓 | +Z 朝推力方向 |
| `Mist` | 常驻：台面薄雾、浮尘和落叶 | 放在舞台原点 |

染色时设置每个粒子系统的 `main.startColor`。名字以 `Fixed` 开头的保持自己的颜色，不要染。除 `SwordTrail`、`SwordGlow`、`SwordGather`、`SpellBody` 和 `Mist` 外都只播放一次，播完由客户端回收。

![特效在 Unity 里的画面](images/effects-preview.png)

### 场

场是玩家用公式写的，引擎不知道它叫什么，所以画面也不看名字。`FieldNature.cs` 每 0.1 秒拿这个场自己的 `mind` 问一遍：球里各处静止的东西、以 10 m/s 飞着的东西，各受多大、朝哪边的力。画什么完全由答案决定，写法变了画面跟着变，不会骗人。

| 场做什么 | 球壁上 | 脚下阵图 | 里面 |
| --- | --- | --- | --- |
| 让东西变慢 | 冰花从边上往里长 | 六出冰花 | 冰晶、贴地的寒雾 |
| 往下压或往上托 | 一圈圈往受力方向走的环 | 外方内圆，往下压时石面变暗 | 竖直的光丝 |
| 往一边刮 | 从一头跑到另一头的碎风 | 指着风向的箭 | 成条的风 |
| 绕着转 | 横着转的碎风 | 旋臂，方向和真的一致 | 打旋的风 |
| 吸 | 往中间收的旋臂 | 朝里的箭头 | 往里飞的光丝 |
| 推开 | 往外扩的环 | 朝外的箭头 | 往外飞的光丝 |
| 只挡外面进来的 | 龟甲 | 龟甲 | 光点 |

- 同时做几件事的场，强的都画，不到最强一件四成的不画。
- 球壁和阵图永远用施放者的颜色，变亮时往同一色里亮：青变冰白，橙变琥珀。
- 图案在边上浓、中间淡，`FieldShell.shader` 里的 `window` 管这件事。改的时候要保证里面的剑和人看得清。
- 场正推着某把剑时，剑附近的球壁会亮起来，亮度就是那一刻的力。
- 阵图躺在球里面，离中心 0.62 个半径，低了就贴着地面；大小正好碰到球壁，所以也能用来看球的范围。外圈随剩下的时间和总量烧掉。
- 球壁上的图案会随总量磨破，但细边一直留到最后，因为快散的场推起来和刚放时一样有力。
- 双方的场叠在一起时，图案和阵图以两个场中间的面为界各画一半，免得青橙混成一团；两个场放在同一处，就按两个人站的方向分。边界和光点不分，两边的范围都看得全。
- 光点和风丝由场的 `mind` 推着走，数量在 `FieldView.cs` 开头。

![七种场。青色是自己放的，橙色是对手放的](images/fields.jpg)

## 布料的波动

骨骼带着整件衣服走，`Pilot.shader` 再让松的地方起波：从系住的一端往下摆走，飞得越快越高。模型第二套 UV 存着每一点绕身体的方位（0 到 1）和松的程度（0 到 1）；负数表示它盖在别的衣服上，只能往外掀，免得里面的袖子穿出来。`_Flutter` 是最大幅度，在 `ArenaLook.cs` 里按材质设；`PilotView.Ripple` 每帧给出波走了多远和风有多大。

## 流畅度

目标是在 3024 × 1964 的屏幕上稳定 60 帧。量法：用 `SceneBuilder.BuildMac` 加 `-filmable -out <临时目录>` 打测试包，再以 `-batchmode -size 3024x1964` 和拍片参数运行，日志里 `Film:` 一行是每帧耗时。2026-12-25 在 M4 上量得中位数约 12 毫秒，百分之一最慢的画面 20 到 27 毫秒。

- `ModelImport.cs` 导入时把台子和远山切成小块，画面外的不画；所有模型自动生成远处用的简化版本。
- 远山不投影：离台子太远，投不到台上，却很费。
- `Haze.shader` 每个像素沿视线取 6 次阴影，是全屏里最费的一步，加步数前先量。
- `BattleCamera.Fit` 限制战斗画面最多 380 万像素，再锐化放大到全屏；文字和标记始终按全分辨率画。
- 衣料里只有带破边或头发的才镂空（`_CUT`），其余按实心画。
- 贺浑、莫问归、剑修每人 26 万到 39 万个三角形，头发占近一半。`SceneBuilder.Pilot` 把 `meshLodSelectionBias` 设为 2，打斗中用简化版本；`Portraits` 拍近照时设回 0。2026-12-26 用贺浑对莫问归量得中位数约 14 毫秒，百分之一最慢的画面 17 到 20 毫秒。
- `Effects.Rehearse` 在第一帧把所有特效在台面下画一遍，减少打斗中第一次出现时的卡顿。
