# 多人同步模型

每个 peer 都在本地模拟 AI 玩家（游戏里没有它的连接），所以任何改变 AI 状态的事必须**恰好发生一次**，再在所有端以相同方式应用。

## Authority（谁做决定）

联机时由房主决定 AI 的行动。`AiMultiplayer.RequiresDecisionSync` 在已连接的房主和客户端上都成立，包括只有一名真人的房间。

## 战斗动作

房主运行决策循环，按出牌顺序向 `ActionQueueSynchronizer` 提交 `PlayCardAction`、`UsePotionAction` 和 `EndPlayerTurnAction`。`AiActionOwnerPatch` 将广播中的玩家 ID 设为 AI；每个客户端用该 ID、战斗卡牌索引和目标生物 ID 重建动作。出牌费用由游戏结算。房主等当前牌执行完毕，再处理下一张或下一轮决策。

客户端和回放仅执行队列中的战斗动作。思考与聊天通过 `AiSyncBus.KindCombatText` 单独显示。所有玩家结束回合、第一阶段结算完毕后，房主才为缺少网络对端的 AI 补发 `ReadyToBeginEnemyTurnAction`。

## 非战斗选择

- **奖励与商店只有房主领取**（客户端等状态快照）。
- **事件与休息处由房主决策后广播**（`AiSyncBus.KindChoice`），每个 peer 都要应用：事件需要每个 peer 的 `EventModel` 前进；休息处需要 AI 的选项在每个 peer 都解析掉，否则 `AfterAllRestSitesCompleted` 在那里挂住。

## 战前同步（`CombatStateSynchronizer`）的两个坑

- **0.113 起房主 RNG / 共享遗物池的广播点在 `CheckSyncCompleted` 里**（`StartSync` 只做快照，`_hasSentRngSet` 保证只发一次）。AI 没有网络对端，原版那个循环永远等不齐，所以补丁整体替换了这个方法 —— 替换时若只保留「齐了就 `SetResult`」，`SyncRngMessage` 就再也没人发：客户端 `_rngSet == null` → `WaitForSync` 不返回 → 第一个房间（涅奥）前黑屏，主机却能正常继续。补发逻辑在 `Compat/CombatSyncRngCompat`（≤0.111.x 没有该字段，`StartSync` 自己会发，helper 直接跳过）。
- **AI 快照闸门的顺序**：房主在 `StartSync` 之后广播 `combat-start` 快照，但客户端的消息可能先到（实测比客户端自己的 `StartSync` 早 4ms）。闸门按「已应用数 / 已消费数」配对，先到就消费掉、不空等 2.5s 兜底；正常顺序到达时仍由 `ApplyNow` 收尾并重跑 `CheckSyncCompleted`。

消息处理器必须在 `RunManager.Launch` 之前注册（`RunLaunchAiSyncPatch`）：开局到 `Launch` 之间的消息会被 `NetMessageBus` 缓冲，并在 `Launch` 里一次性派发，那时还没有 handler 的消息会被直接丢弃并报 `no message handlers are registered for that type`。

## 状态复制

`Compat/AiStateSync` + `AiSyncBus.KindState`：房主广播 AI 的 `SerializablePlayer`（牌组 / 遗物 / 药水 / 金币 / RNG / 遗物抓包）。时机：AI 入队时、`CombatStateSynchronizer.StartSync`、以及奖励 / 事件 / 商店之后。客户端在战斗未进行时应用 `Player.SyncWithSerializedPlayer`；战前那次由快照闸门守着（`CombatStateSynchronizerPatch`），带 2.5s failsafe。

## 校验和

AI 的遗物抓包从 `NetFullCombatState` 里剥掉（`AiChecksumNormalizePatch`），因为它单独复制；其余照常参与校验。

## 绝不把 AI 的选择/战利品当作本地玩家广播

`RewardSynchronizer.SyncLocal*` 和 `PlayerChoiceSynchronizer.SyncLocalChoice` 会盖上**发送者**的 id，所以不用于 AI（`AiChoiceBroadcastSkipPatch`）。AI 动作经 `ActionQueueSynchronizer.EnqueueAction` 重新归属（`AiActionOwnerPatch`），客户端据此为 AI 重建动作。

## 传输层与大堂

- 发往保留 AI NetId 的定向消息直接丢弃（`AiPeerTransportPatch` / `SteamHostAiPeerSkipPatch`）：原版的 `StartRunLobby` / `LoadRunLobby` 用逐玩家定向消息宣告加入，Steam 房主对假 peer 会抛异常，曾把正在加入的人类踢下线。
- 读档：`LoadGameScreenHostPatch` 在 `InitializeAsHost` 时把 AI 立刻写进 `ConnectedPlayerIds`——AI 发不出 `ClientLoadJoinRequestMessage`，否则每次读档都弹警告甚至卡流程。
- 大厅注入：标准大厅由角色选择 / dsh 的 `ai_join` 添加 AI；daily / custom /（0.113.1+）Dread / Blitz 由 `AutoLobbyAiPatch` 自动添加并准备。
- 第三方 mod 兼容（Multiplayer Limit Break）：MLB 只按真实 lobby 消息回填每个 peer 的扩容能力，而 AI 只是 `lobby.Players` 里没有连接的假玩家——不登记就会常驻「因不兼容客户端已禁用」，并在名单凑够 4 人时把下一个真人用 `NetError.ModMismatch` 拒之门外（原版弹「模组不一致」，实际模组完全一致）。`Compat/MlbPeerCompat` 在房主侧用反射把 `MlbPeerCapability.Local` 写进 MLB 自己的 `MlbLobbyProtocolState`（加入时登记、移除时清理，重复调用幂等），使它的大厅状态条、入房校验和开局快照口径一致；AI 仍照常占一个席位。

## 显示名同步

`Compat/AiNicknameSync` 用 `AiNicknameMessage` 广播昵称：房主在 AI 加入时发一次，其它 peer 存值并刷新 nameplate（见 [architecture.md](architecture.md) 第 4 节）。

## 相关补丁

`CombatStateSynchronizerPatch`、`CombatSyncAiStatePatch`、`SteamHostAiPeerSkipPatch`、`AiActionOwnerPatch`、`AiChoiceBroadcastSkipPatch`、`AiChecksumNormalizePatch`、`CombatTurnTransitionPatch`、`LoadGameScreenHostPatch`——逐个说明见 [patches.md](patches.md)。
