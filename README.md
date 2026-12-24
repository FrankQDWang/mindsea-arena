# mindsea-arena

MindSea Arena（识海·演法场）：一款 3D 实时斗法游戏。没有预设招式，玩家借助 Agent 自创功法，再带进演法场对战。

使用 Unity 6.7 LTS 开发，规则由 [mindsea-core](https://github.com/FrankQDWang/mindsea-core) 裁定。

## 现状

可以亲自上场对战 Agent，也可以看两个 Agent 对战。兵器和功法已经能用，法术和符咒还没有接入。

![两个 Agent 对战结束时的游戏画面](docs/images/duel.jpg)

- [架构与第一版范围](docs/architecture.md)

## 运行

用 Unity 6000.7.1f1 打开本目录，打开 `Assets/Scenes/Arena.unity`，点播放。菜单 `MindSea` 里可以重建场景、批量跑配置对战。命令行打包 Mac 版到 `Builds/MindSea.app`：

```sh
Unity -batchmode -quit -projectPath . -executeMethod Mindsea.Game.Editor.SceneBuilder.BuildMac
```

双方的配置放在 `Assets/StreamingAssets/Loadouts/`，每个文件夹是一套。

场景由 `Assets/Scripts/Editor/SceneBuilder.cs` 生成，要改场景就改这个脚本。

## 模型

模型由 `ArtSource/` 里的 Blender 脚本生成，修改脚本后重新导出，不直接改 FBX：

```sh
Blender --background --factory-startup --python ArtSource/cultivator.py -- Assets/Art/Models/Cultivator.fbx
Blender --background --factory-startup --python ArtSource/weapons_and_stage.py -- Assets/Art/Models
```
