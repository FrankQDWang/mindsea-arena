# mindsea-arena

MindSea Arena（识海·演法场）：一款 3D 实时斗法游戏。没有预设招式，玩家借助 Agent 自创功法，再带进演法场对战。

使用 Unity 6.7 LTS 开发，规则由 [mindsea-core](https://github.com/FrankQDWang/mindsea-core) 裁定。

## 现状

Unity 工程还没有建立。目前有文档和第一版模型。

![第一版模型预览，Blender 渲染，非游戏画面](docs/images/art-preview.png)

- [架构与第一版范围](docs/architecture.md)

## 模型

模型由 `ArtSource/` 里的 Blender 脚本生成，修改脚本后重新导出，不直接改 FBX：

```sh
Blender --background --factory-startup --python ArtSource/cultivator.py -- Assets/Art/Models/Cultivator.fbx
Blender --background --factory-startup --python ArtSource/weapons_and_stage.py -- Assets/Art/Models
```
