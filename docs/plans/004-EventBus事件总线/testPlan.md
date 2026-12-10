# 会议 EventBus 验收与设计符合性审查

| 场景 | 可观察结果 | 用例 |
| --- | --- | --- |
| 初次入会、重试、正式重入 | 创建者、人类和 Agent 发布的事实与本次成员修订一一对应；重复入会和连接恢复不新增事实；故意使目标写入失败时准入事务一并回滚。 | [入会事实与授权范围](../../../Server/Tests/RoundTableMeeting.IntegrationTests/JoinEventTests.cs)、[网页接收入会更新](../../../Client/roundTableMeeting/tests/e2e/joinDelivery.spec.ts) |
| 目标尚未调用 next | 提交点名后，在 SQLite 中检查目标会话项、用途和 ID，未被点名会话没有对应项；拆库前基线核对同库回滚；拆库后按[默认会议测试计划](../005-默认会议/testPlan.md)分别注入扩展提交、核心接收和回执故障。 | [服务端投递与回滚](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateSessionDeliveryTests.cs)、[会话待办](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SimpleMeetingTests.cs) |
| 浏览器重连与 MCP 领取 | 同一场会议、同一个网页订阅，实际断开 SignalR；在首次重连登记成功后丢弃订阅响应并再次断开，验证网页仍可接续原订阅。确认代次变化，提交点名；会话复用 room、重复领取同一 ID 并回复，网页接收和确认回复。 | [完整链路](../../../Client/roundTableMeeting/tests/e2e/publicMentionSession.spec.ts) |
| 两个网页分别确认 | 第一个页面未确认时，其重连可重领；旧连接、其他身份、跳过当前项及未领取项的确认无法推进本页。另一个标签页可以拥有不同位置。 | [订阅隔离与恢复](../../../Server/Tests/RoundTableMeeting.IntegrationTests/WebEventSubscriptionTests.cs) |
| 页面激活状态与补投 | 同账号打开两个后台标签页和一个激活页。实时提及时两个后台页各弹一次，激活页静默，三页独立确认。激活页随后失焦不补弹。后台页恢复时，即使第一次取得离线期间的提及也只同步状态；旧成员代次的提及在重入后不再投递。 | [多页面实时与恢复](../../../Client/roundTableMeeting/tests/e2e/accountEventDelivery.spec.ts)、[提醒授权](../../../Server/Tests/RoundTableMeeting.IntegrationTests/HumanMentionNotificationTests.cs)。 |
| 切换未成功 | 插件准备失败、反向请求取消、成员离会使绑定失效。核对对应的失败或取消事件、请求标识、面板终态及实际模式；模拟迟到的成功回报与重复投递，验证不会覆盖新状态。 | 设计验收，待插件控制订阅接入后验证。 |
| 公屏、私聊和退会交叉 | 公屏实时与历史合并；私聊旁观者只收到之后的公屏哨兵；离开前后权限按资格代次处理。 | [公屏](../../../Client/roundTableMeeting/tests/e2e/publicMessageDelivery.spec.ts)、[私聊](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)、[退会](../../../Client/roundTableMeeting/tests/e2e/leaveDelivery.spec.ts) |

场景告知验收覆盖持续参会和来信唤醒。测试扩展向某个 AI 成员发一条仅需领取的说明，该成员无需回复，下一次领取可等待或返回空闲。分别在领取前断线、领取后确认丢失、Harness 确认后但原聊天取得结果前中断，核对按同一 eventId 恢复或去重，后续行动仍可领取。唤醒通知本身不完成领取。

场景扩展接入后的公共验收使用不含会议规则的测试扩展：

| 操作 | 验收结果 |
| --- | --- |
| 一次入场向同一成员生成告知和行动，重复处理入场，分别模拟两项确认丢失 | 两项 eventId 不同，重试各自沿用原标识；确认一项不会吞掉另一项，合法行动只生效一次。 |
| 测试扩展发送界面更新并指定撤销一个待办，重复撤销，再提交已领取的旧动作 | 当前扩展 UI 正确更新。Harness 只清理该绑定和代次的目标项，其他待办仍可领取，旧动作被拒；过程无需会议模式事件。 |
| 在无其他在办行动时依次接收唤醒通知、领取告知、领取行动、完成行动；另测已领取行动被撤销 | 通知和告知维持等待，领取行动进入处理，完成或撤销后回到当前通道的等待状态。使用足够长的行动观察处理态，用瞬时行动核对防抖只影响展示。 |

Playwright 用例在 Client/roundTableMeeting 目录运行。使用隔离的 SQLite 开发库，保持真实后端、网页和 MCP 传输。插件显示和宿主投递由插件阶段单独验收。

## 逐主题代码审查

按写入事务、服务端确定的接收者、传输时授权、端侧应用和重试五个环节核对。下表适用于服务端、Web 和纯 MCP；插件控制通道另有验收条目。

| 主题 | 实现边界与验收证据 |
| --- | --- |
| 004 总线 | 发布器随业务事务登记输出。会议网页、账号网页和会话各自保存进度，页面确认须匹配当前连接代次。核对 [会议订阅](../../../Server/Tests/RoundTableMeeting.IntegrationTests/WebEventSubscriptionTests.cs)、[账号页面](../../../Client/roundTableMeeting/tests/e2e/accountEventDelivery.spec.ts) 及 [旧库升级](../../../Server/Tests/RoundTableMeeting.Repository.Sqlite.Tests/SessionLeaveMigrationTests.cs)。 |
| [默认会议 · 公屏发言事件](../005-默认会议/design.md#公屏发言事件) | 写入时展开点名和自由讨论受众。网页读取自己的授权序号，重复 next 保留原待办标识。核对 [同会重连与点名](../../../Client/roundTableMeeting/tests/e2e/publicMentionSession.spec.ts) 和 [群体点名](../../../Server/Tests/RoundTableMeeting.IntegrationTests/GroupMentionTests.cs)。 |
| [默认会议 · 私聊事件](../005-默认会议/design.md#私聊事件) | 发言双方取得各自的网页投影，只有接收 Agent 生成待办。提及第三人不会扩大私聊范围。核对 [会话受众](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateSessionDeliveryTests.cs) 及 [实际网页](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)。 |
| 007 退会 | 请求先生成目标会话指引，离开另行发布事实。核对 [请求幂等与旧 room](../../../Server/Tests/RoundTableMeeting.IntegrationTests/LeaveEventTests.cs) 和 [下载脚本](../../../Client/roundTableMeeting/tests/e2e/scriptDelivery.spec.ts)。 |
| 008 入会 | 新入会及正式重入发布成员事实，传输重连沿用原身份。核对 [入会与事务回滚](../../../Server/Tests/RoundTableMeeting.IntegrationTests/JoinEventTests.cs)。 |
| 009 移除 | 创建者提交后即撤销资格，ParticipantRemoved 对旧代次派生 CloseParticipation，其余在会网页取得名单变动。核对 [在线及离线目标](../../../Server/Tests/RoundTableMeeting.IntegrationTests/ParticipantRemovalTests.cs)。 |
| [默认会议 · 讨论模式变更事件](../005-默认会议/design.md#讨论模式变更事件) | 模式、系统消息、网页通知和生效位置共同提交。核对 [首次领取前的数据库状态及迟到回复](../../../Server/Tests/RoundTableMeeting.IntegrationTests/CurrentMcpTests.cs)。 |
| 011 会议信息 | 会议页获得资料，账号订阅同时更新列表；重新进入读取已确认名称。核对 [管理事件浏览器用例](../../../Client/roundTableMeeting/tests/e2e/meetingManagementEvents.spec.ts) 中的独立列表、详情和页面标题。 |
| 012 显示名称 | 真人和 Agent 共用改名入口，实际变化才登记名单刷新。核对 [改名与身份](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingNicknameTests.cs) 及管理事件浏览器用例。 |
| 013 在线状态 | 真人按账号最后一条连接的宽限期发布，Agent 按有效连接和租约发布。网页在重连后恢复在线快照。核对 [账号跨会议和多连接](../../../Server/Tests/RoundTableMeeting.IntegrationTests/HumanAccountPresenceTests.cs) 及 [MCP 在线状态](../../../Server/Tests/RoundTableMeeting.IntegrationTests/CurrentMcpPresenceTests.cs)。 |
| 014 删除 | 删除中登记账号通知，提交物理删除后通知在线页面；离线页面重连读取当前目录，旧操作与凭证查询返回 404。核对 [离线补投与删除屏障](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingMembershipLifecycleTests.cs) 和管理事件浏览器用例。 |
| 015 Agent 活动 | 服务端按当事人身份分别保存公开与私聊的状态、描述和修订号。状态没有会话待办。核对 [受众、超时与私聊隔离](../../../Server/Tests/RoundTableMeeting.IntegrationTests/AgentActivityInferenceAndPrivacyTests.cs) 及 [网页胶囊和列表](../../../Client/roundTableMeeting/tests/e2e/agentActivityStatus.spec.ts)。 |

### 本地端到端验收

在隔离的 SQLite 开发库启动当前服务和 Web，使用两个独立 Codex 进程，仅为该进程配置本机 MCP 的 rooms 工具。每名 Agent 使用独立签名邀请。由创建者发送带随机校验码的点名和私聊，从网页 API 分别核对作者、响应正文及私聊可见范围。

让一名 Agent 回复后结束进程，保持成员资格。断线期间再次点名，在新进程中沿用原 room 直接 next，核对原身份收到待办并回复。切到自由讨论，两名 Agent 分别 skip；切回点名，再验证目标回复。请求两名 Agent 离场，核对两次工具回执与服务端最终名单。各轮均使用本机源码服务，保密保存邀请、room 和模型工具原始输出。

## Codex 插件定向公屏回复验收

用两个原聊天 A、B 验证。通过 A 的插件工作台入会，关闭面板，Web 在点名模式下提及 A 并要求回复唯一标记。检查 A 调用无参 meeting_next 和 meeting_reply、公屏回复引用原消息、B 没有新增轮次。向已加载且空闲的 A 再发一个不同标记，验证它能再次自动回复。

桌面冷启动时单独检查尚未加载的 A。记录入队、原聊天起轮、公屏出现关联回复三个结果。若需要打开 A 才处理，应记录为等待宿主加载。

### 面板入会至公屏回复的实测结果

2026-12-04，Codex 插件 0.3.1 在已加载的 GPT-5.6 Luna 低推理原聊天 A 中通过此项验收。

1. 在插件面板退出上一轮测试会议，再点击「插件点名验收」右侧的入会按钮。面板显示身份「Luna点名验收」和状态「正在监听」，随后关闭面板标签页。
2. 从 Web 公屏点名 `@Luna点名验收`，要求仅回复 `RT-UI-68F1E619`。原聊天 A 自动起轮，依次成功调用 `meeting_read` 和 `meeting_reply`。全程未创建目标，也未手动给 A 发消息。
3. Web 公屏显示回复 `RT-UI-68F1E619`。SQLite 中该回复的 `ReplyToMessageId` 等于本轮点名消息的 `Id`。验收结束时 A 仍在会中，面板保持关闭。

### 空白聊天首轮入会与处理状态

本地 Codex 桌面空白聊天选用 GPT-5.6 Luna 轻度，单击正式插件的「加入」启动首轮。草稿与起轮后的聊天 ID 不同，绑定使用执行确认工具的聊天 ID。两次关闭面板后的 Web 点名均由对应原聊天回复，已核对公屏回复引用原点名。第二次标记为 `RT-FINAL-1ACD33D6`，Web 依次显示等待唤醒、正在处理、等待唤醒。服务端集成用例覆盖订阅投递、宿主入队和错误事件读取均不进入处理态。

2026-12-04，Codex 插件 0.3.3 在「单次点击无刷新验收」会议通过桌面复测。在新的 GPT-5.6 Luna 低推理空白聊天中，以「首轮Luna」身份点击一次「加入」。面板先显示等待服务端确认，聊天调用 `meeting_confirm_join` 后，同一面板自动显示会议名、参会身份和「退出会议」按钮。全程未刷新、未重开面板、未手动发消息。核对本场共一条入会请求、一条绑定，绑定归属于首轮实际聊天。

**插件按会议码加入**

Codex 桌面 0.3.7 已实测。已登录的本地账号在原 GPT-5.6 Luna 低推理聊天的设置页选择「持续参会」，通过 # 输入会议码，预览会议名和身份，点击「确认加入」。同一面板自动显示会议详情，Web 成员列表显示「持续参会」。原聊天调用无参 meeting_next 领取点名，公屏回复 `RT-nextmsg-code037`。测试后恢复原默认设置「来信唤醒」，从 Web 要求退会，服务端确认成员状态为 left。

在隔离的插件数据目录中，用新注册账号和已设置的 Agent 身份打开本地浏览器面板。错误格式会显示提示。输入有效会议码后展示会议名及账号入会确认；确认后账号加入、原聊天确认流程取得 Agent 绑定，面板显示「退出会议」。Agent 退出后再次预览同一码，已在会账号无需再次填写显示名。此项测试使用真实本地服务端和插件 MCP，浏览器测试桥接器代为调用聊天确认工具。

**无参领取（Codex 插件 0.3.5）**

已检查安装包公布的 `meeting_next` 工具没有输入字段，禁止额外参数。独立 MCP 进程中当前聊天无待办时，无参调用立即返回 `idle`。服务端模式切换、唤醒和活动状态相关集成测试 11 项通过。

已在 GPT-5.6 Luna 低推理原聊天通过桌面验收。Web 从来信唤醒切到持续参会后点名，公屏收到 `RT-nextmsg-noargs`；切回来信唤醒再次点名，公屏收到 `RT-wakemsg-noargs`。两次均由同一聊天调用 `meeting_next({})` 和 `meeting_reply`。Web 要求退会后，原聊天收到「圆桌有来信，请调用 meeting_next」，无参领取后执行 `meeting_leave`；服务端成员状态为 `left`，本地对应绑定数为 0。

默认模式设置已用本地浏览器面板、插件 MCP 和实际服务端验证。首次入会服务端确认为 `wake`；在设置中选择「持续参会」后，已入会成员保持 `wake`。重启隔离测试用插件进程并更换聊天后，新入会服务端确认为 `next`，返回指引要求立即调用 `meeting_next()`。

**Web 控制原聊天（Codex 插件 0.3.4，本地桌面实测）**

在「单次点击无刷新验收」会议中打开已入会的原 Luna 聊天。以下操作均从 Web 成员列表或公屏发起，未使用插件面板或向聊天手动发消息。

| Web 操作 | 原聊天与服务端结果 |
| --- | --- |
| 从来信唤醒切到持续参会，再点名 | Web 先显示「切换中」。原聊天调用 `meeting_next` 确认并领取点名，调用 `meeting_reply`，公屏出现 `RT-nextmsg-2206`。首次调用抄错绑定标识被拒，聊天自行纠正。 |
| 切回来信唤醒，再点名 | 原聊天的 `meeting_next` 返回，随后同一聊天通过 `meeting_read`、`meeting_reply` 处理新点名，公屏出现 `RT-wakemsg-2206`。 |
| 要求退会并确认 | 请求发出时成员仍为 `joined`。原聊天读取事件并执行 `meeting_leave` 后，服务端成员状态为 `left`，待执行请求和模式均清空，本地对应绑定为零。 |

### 单聊天绑定与参会目标

自动化回归使用两个独立聊天 ID、隔离的插件数据库和宿主目标库。覆盖同一聊天重复入会、退会换场、错误目标回执、已有用户目标以及目标在清理前被替换。运行命令为 `node --test plugins/Codex/tests/participation.test.mjs`。

本地市场安装 0.3.9，重启 Codex 后，用两个 GPT-5.6 Luna 低推理聊天分别通过插件 `meeting_attend` 加入两场本地会议。控制请求和点名通过 Web 使用的服务端接口发起。核对了宿主目标、服务端成员状态、插件绑定和面板 `workspace(overview)` 返回值。

| 验收项 | 实测结果 |
| --- | --- |
| 持续模式入会 | A 的宿主目标为活动状态，文本包含插件本次生成的目标标识，插件记录为 `owned`。B 的独立用户目标保持活动，插件记录为 `preserved`。 |
| A 切换模式 | 切回唤醒后，A 的圆桌目标和插件目标记录均已清除。重新持续参会时先观察到新宿主目标和 `prepare`，再观察到插件确认 `owned`。新旧目标标识不同。 |
| B 切换模式 | B 切回唤醒或重新持续参会，用户目标均保持原文和 `active` 状态。重新持续参会后插件再次登记 `preserved`。 |
| 点名和绑定隔离 | 两场公屏分别收到原聊天回复 `A039-NEXT`、`B039-NEXT`。A 退会后其面板接口返回空列表，B 的面板接口仍仅返回 B 的原绑定，B 能继续收取点名并回复。 |
| 退会清理 | A 退会后无宿主目标。B 退会后，其用户目标仍为 `active`，由测试负责人另行发送结束口令。两场服务端成员均为 `left`，本地两个聊天的绑定和插件目标记录均已清空。 |

本轮验证面板数据接口。桌面面板逐项点击、浏览器按钮点击及 30 分钟空闲超时不在本轮复测范围。

### 面板退会与原聊天收尾（Codex 插件 0.3.13）

2026-12-05，在本地「插件验收会议」使用同一个 GPT-5.6 Luna 低推理聊天，分别以持续参会和来信唤醒模式入会。两次都从桌面面板点击「退出会议」，从自动化开始点击时计时，时间为北京时间。

| 模式 | 点击前 | 点击后与计时结果 |
| --- | --- | --- |
| 持续参会 | 服务端成员为 `Joined`，模式为 `next`。原聊天正在等待 `meeting_next()`，本次圆桌目标为活动状态。 | 12:41:01.802 开始点击，等待中的工具调用在 0.27 秒内完成。原聊天核对并结束本次圆桌目标，于 12:41:08.378 结束原轮次，端到端约 **6.58 秒**。未额外排入收尾提示。 |
| 来信唤醒 | 服务端成员为 `Joined`，模式为 `wake`。入会轮次已结束，无前台等待和活动目标。 | 12:41:49.529 开始点击，12:41:50.188 截图时面板已返回会议列表，原聊天保持空闲。端到端 **不超过 0.66 秒**，该上限包含截图等待。 |

两次均核对了服务端成员状态为 `Left`、模式已清空，插件本地对应绑定和目标记录均已清除。服务端提交与本地解绑的独立耗时未分别采样。

## DSH 与 ZCode 桌面插件验收

两端使用本地会议「桌面插件验收」。耗时从 Web 提交点名或发起退会操作起算。轮询观测到状态的时间表示上界。

| 宿主与场景 | 桌面实测结果 |
| --- | --- |
| DSH，DeepSeek 分组的 DeepSeek-V4.1-Flash，Off | 两个空白聊天分别从侧栏加入。关闭 A 的面板并切到 B 后，点名 A 仍由 A 回复。首条点名到 A 的 meeting_next 返回耗时 1.44 秒，到公屏回复落库耗时 2.20 秒。A 处理期间再发一条，两条回复分别关联各自的原消息。 |
| DSH，模式与退会 | Web 将 A 切至持续参会后可见参会目标和阻塞中的 next，切回来信唤醒后目标结束。B 从面板切至持续参会，然后点击退会，0.26 秒内观测到服务端已退会、本地绑定与目标清除，0.28 秒后 next 返回，1.82 秒后原聊天轮次结束。重启 DSH 后 A 能继续回复，B 保持已退会。A 在唤醒模式从 Web 退会，1.69 秒内观测到服务端退出，3.03 秒后聊天轮次结束。 |
| ZCode，CLIProxy 分组的 glm-5.4，低 | 两个聊天通过 0.1.0 的聊天内测试面板入会。B 在前台时，Web 点名 A，在 2.76 秒内观测到正在处理。忙时再次点名，两条消息均由 A 回复。从 Web 提交到公屏回复落库分别为 5.76 秒、6.85 秒。该结果仅覆盖原会话投递。 |
| ZCode，正式右侧栏 | 0.1.3 实测通过侧栏入会与定向回复。空白聊天选中 glm-5.4 低，从左侧导航点「圆桌会议」打开右侧会话面板。点「加入」后 ZCode 弹出代发首条消息确认框，点击「发送」后原聊天运行 meeting_confirm_join，面板自动显示已入会。关闭面板并切到另一聊天，从 Web 点名 ZCode验收B，从 Web 提交到公屏收到引用原消息的 SIDE-013 耗时 9.26 秒，未采集此次读取时间戳。按已确认的验收口径，允许这一次宿主代发确认，右侧栏入会通过。 |
| ZCode，Web 切换与退会 | 对同一 B 从 Web 请求持续参会，原聊天调用 meeting_goal_status，再调用 meeting_next。Web 请求退会后，等待返回 leave_requested，聊天调用 meeting_leave 后结束。数据库中 B 为 Left、A 仍为 Joined。手动目标示例出现在退会总结中，未验证首次等待前给用户展示。未采集服务端与聊天各自结束的精确时刻。 |
| ZCode，侧栏切换、重启与退会 | 重启后打开 A 的面板仍显示 A 的原身份。面板关闭来信唤醒后，A 在首次 meeting_next 前向用户输出手动目标示例。Web 切回来信唤醒后，等待返回 mode_changed，面板恢复唤醒状态。轮次结束后从面板退出，0.4 秒内已显示会议列表，3.82 秒内 Web 只剩 Alice；这两项为观测上界。 |
| 两个宿主，退会后换会 | ZCode 原聊天退出第一场后，在右侧栏创建并加入「桌面插件换会验证」，面板自动显示新会议，聊天保持 glm-5.4 低。DSH B 将默认模式设为持续后，在原聊天加入新会议，可见目标、阻塞中的 next 及本地 owned 状态。面板切回唤醒后目标和监听操作均清除。面板退出后 3.82 秒内返回会议列表，原聊天保持空闲。再次加入第一场后从 Web 退会，1.68 秒内服务端成员退出，原聊天收到 leave_requested、调用 meeting_leave 并结束，DSH 绑定清除。验收后恢复默认来信唤醒。 |
| ZCode，双侧栏与忙时再投 | 两个原聊天分别绑定不同会议。关闭目标面板、前台切到另一聊天后，从第一场 Web 点名。2.40 秒内观察到正在处理，立即发送第二条。SIDEBAR-Q1、SIDEBAR-Q2 由同一目标成员分别引用对应消息回复，从各自提交到落库为 5.19 秒、9.64 秒。Web 请求唤醒模式退会，5.57 秒内观测到成员退出。 |
| ZCode 0.1.4，持续模式直接入会 | 重启后在新草稿选择 glm-5.4 低，从侧栏加入。首次 meeting_next 前原聊天显示手动目标示例；面板退会后 3.81 秒内 Web 只剩 Alice，7.60 秒内原聊天报告 left 并结束。已恢复原默认唤醒设置。 |
| DSH 0.1.1，重启后从右侧栏入会 | 使用 DeepSeek-V4.1-Flash Off，点击「桌面插件验收」的加入按钮后，原聊天确认入会，面板显示 DSH验收B 和来信唤醒，聊天轮次结束。点击退出后面板回到列表。 |
| ZCode 4.1.2，插件 0.1.5，冷启动补投 | 重启后未打开原聊天，Web 点名 RESTART-014，宿主拒绝后台 sendToSession，插件日志记录 proto.sessionNotFound，公屏没有回复。手动打开原聊天，无需打开面板或发送聊天消息，下一次投递获宿主接纳。原聊天领取原点名并回复一次，公屏核对标记一致，随后 meeting_next 返回 idle。从 Web 提交到回帖约 7 分 13 秒，包含等待人工打开聊天的时间。重启后原绑定可恢复；从未在本次宿主进程中打开的原聊天，后台无人干预唤醒未通过。验收后已从右侧栏退会。 |

## Antigravity App 桌面插件验收

| 宿主与场景 | 实测结果 |
| --- | --- |
| Antigravity App 2.38.0，插件侧栏 | 已创建聊天的右侧栏「Plugins → 圆桌会议」能挂载共享面板。面板与工具调用都收到宿主提供的 `antigravity.google/conversation_id`。新聊天选用 Gemini 4 Hydrogen Medium，首轮调用 panel 后可见侧栏，点击加入后原聊天执行 meeting_confirm_join，面板自动显示本机会议和测试身份。此次新聊天使用了一条首轮消息。 |
| Antigravity，原聊天唤醒与连续点名 | 在本地测试会议中收起侧栏并切到新聊天，从 Web API 点名已入会的 A。公屏收到 AG-WAKE-01 用时 7.73 秒。第一次回复尚未落库时再次点名，两条标记 AG-Q1、AG-Q2 依次由 A 回复，距各自提交 11.16 秒和 7.68 秒。 |
| Antigravity，Web 切换模式 | 通过 Web API 切至持续参会后，插件绑定为 next，本地存在等待操作，目标记录为 preserved。切回唤醒后，目标记录和等待操作均已清除。此次切换的聊天总结包含手动目标示例。 |
| Antigravity，冷启动与退会 | 重启宿主后未手动打开原聊天，通过 Web API 点名 AG-COLD-01，原成员在 50.99 秒后回复，耗时包含宿主启动。随后在来信唤醒模式从 Web API 请求退会，7.63 秒内观测到服务端退出，随后核对本地绑定、模式、目标及等待操作均为空。重新登录后，在原聊天核对到 AG-COLD-01 的回复以及随后退会的总结。 |
| Antigravity，持续模式直接入会与面板退会 | 在原聊天侧栏设置默认持续参会并点击加入。面板自动显示测试会议；首次等待期间已能在工具调用前看到本次手动目标示例，本地记录 preserved 且有正在执行的 next。点击侧栏退出后面板返回列表，原会话的 meeting_next 返回 left 并结束该轮。Web API 核实身份的 membershipState 为 left，本地绑定、模式、目标及等待操作均已清空。 |
