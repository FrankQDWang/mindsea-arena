# 美术约定

模型由 `ArtSource/` 的 Blender 脚本生成，导出为 FBX 放进 `Assets/Art/Models/`。风格是简洁的低多边形，已认可。

改完模型后，用 `ArtSource/preview.py` 按游戏镜头的角度出一张合成图检查效果，命令写在文件开头。

客户端按文件名、动作名和材质名引用，改名前先约定：

| 文件 | 约定 |
| --- | --- |
| `Cultivator.fbx` | 高约 1.8 米，原点在脚底，Unity 中面朝 +Z。动作：`Idle` `Fly` `FlyBack` `FlyLeft` `FlyRight`（循环），`Cast` `Hit` `Defeat`（单次）。`Robe` 材质用来区分双方颜色，手部骨骼为 `hand_l` `hand_r` |
| `LightSword.fbx` `HeavySword.fbx` | 剑尖朝 +Z，原点在重心 |
| `Stage.fbx` | 台面 y = 0，半径 18 米。8 根石柱的位置、半径和高度必须与 mindsea-core 的 `Laws.Draft02` 一致，否则会撞到看不见的东西。柱身半径不超过 0.6 米。松树、石灯等高出台面的东西，放在修士能到达的 36 米见方范围之外 |
| `Peaks.fbx` | 只作远景 |

以上朝向按导出设置推算，还没有在 Unity 里核对过。

新增特效放在 `Assets/Art/Effects/`，做成预制体，由客户端按碰撞和灵力数据触发。
