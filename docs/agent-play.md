# 让自己的 Agent 上场

你可以让自己的 Agent（Codex、Claude Code、Antigravity 或其他支持 MCP 的）操纵一个人物：替你打、当你的对手，或者两个 Agent 对打。不需要 API key，用的是你自己已经登录的 Agent。

![Codex 和 Antigravity 对打](images/agents.jpg)

## 怎么用

玩家请用 `~/MindSea`（你的用户文件夹下的 `MindSea`），创造招式和上场打都在这一个文件夹里：

1. 第一次用，先放好创造台：在备战界面点“用我的 Agent 创造新招式”，或照[创造台的说明](https://github.com/FrankQDWang/mindsea-forge#接入你的-agent)让 Agent 自己安装。
2. 用你的 Agent 打开 `~/MindSea`，对它说“上场打一场”。问你是否信任这个文件夹、是否允许使用 `mindsea` 时，都选允许。先开 Agent 还是先开游戏都行。
3. 在备战界面把“我方”或“对手”选成“你的 Agent”。下面的小字显示“已接入”就可以点开始。

想让它演一个 NPC，直接在对话里告诉它角色，例如“你是守灵脉的老前辈，话少，看不起花招”。它说的话会显示在屏幕上。

不想用这个文件夹，也可以把游戏的地址直接加进自己的 Agent。这样接的话，一定要先开游戏，再开 Agent，否则它找不到游戏。名字用 `mindsea`，地址是 `http://127.0.0.1:47620/mcp`：

| Agent | 命令 |
| --- | --- |
| Codex | `codex mcp add mindsea --url http://127.0.0.1:47620/mcp` |
| Claude Code | `claude mcp add --transport http mindsea http://127.0.0.1:47620/mcp` |
| Antigravity | `agy mcp add mindsea http://127.0.0.1:47620/mcp` |

## 谁管什么

大模型想一次要几秒，跟不上每一剑，所以分成两层：

- **Agent 管战术。** 每隔几秒看一次战况，决定去哪里、怎么出手、要不要变招、法术放不放、用哪件兵器。
- **功法管细节。** 剑怎么飞、什么时候闪、符咒何时触发，仍由配置里的功法决定。瞄准由游戏代劳。

命令一直有效，直到 Agent 改它。战斗不会停下来等它。没接入，或者超过 15 秒没有新命令时，由内置 Agent 接着打，屏幕上会写明。

有的功法自己走位，不听移动键。这时 Agent 的走位命令也不起作用，它会被告知这一点。

## 接口

游戏运行时在 `127.0.0.1:47620` 提供 MCP（Streamable HTTP），只有本机能连，带网页来源的请求一律拒绝。只有两个工具：

- `join`：等到开打并坐下，返回规则、自己的功法原文、对手配置的简介和当前战况。最多等 40 秒，返回 `waiting` 就再调用一次。
- `act`：下一道战术，默认过 2 秒返回最新战况。受重伤、对手放法术或独占灵脉时会提前返回。没写的项保持原样。

`act` 的参数、取值和含义以工具自带的说明为准，写在 `Assets/Scripts/AgentLine.cs`。

Agent 的命令会变成和真人一样的按键（`InputFrame`），所以战斗记录和重放照常可用。`battle.json` 的 `PlayedBy` 会写明是哪个 Agent、下了多少次命令。

代码分三处：`McpServer.cs` 收发消息，`AgentLine.cs` 安排座位、汇报战况，`OrderControl.cs` 把战术变成按键。

## 开发和录像检查

本仓库的 `Agent` 文件夹是给开发用的，直接连游戏，要先开游戏再开 Agent。

```sh
Unity -batchmode -projectPath . -executeMethod Mindsea.Game.Editor.FilmCommand.Run -film 文件夹 -frames 5400 -pair 回马,坠岳 -guest 01 -wait 40
```

`-guest` 指定哪几方留给外接 Agent，`-wait` 是开打前等它们接入的秒数。
