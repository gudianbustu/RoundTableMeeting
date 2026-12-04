# 会议 EventBus 验收与设计符合性审查

| 场景 | 可观察结果 | 用例 |
| --- | --- | --- |
| 初次入会、重试、正式重入 | 创建者、人类和 Agent 发布的事实与本次成员修订一一对应；重复入会和连接恢复不新增事实；故意使目标写入失败时准入事务一并回滚。 | [入会事实与授权范围](../../../Server/Tests/RoundTableMeeting.IntegrationTests/JoinEventTests.cs)、[网页接收入会更新](../../../Client/roundTableMeeting/tests/e2e/joinDelivery.spec.ts) |
| 目标尚未调用 next | 提交点名后，在 SQLite 中检查目标会话项、用途和 ID，未被点名会话没有对应项；派生项写入失败不产生半条业务消息。 | [服务端投递与回滚](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateSessionDeliveryTests.cs)、[会话待办](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SimpleMeetingTests.cs) |
| 浏览器重连与 MCP 领取 | 同一场会议、同一个网页订阅，实际断开 SignalR；在首次重连登记成功后丢弃订阅响应并再次断开，验证网页仍可接续原订阅。确认代次变化，提交点名；会话复用 room、重复领取同一 ID 并回复，网页接收和确认回复。 | [完整链路](../../../Client/roundTableMeeting/tests/e2e/publicMentionSession.spec.ts) |
| 两个网页分别确认 | 第一个页面未确认时，其重连可重领；旧连接、其他身份、跳过当前项及未领取项的确认无法推进本页。另一个标签页可以拥有不同位置。 | [订阅隔离与恢复](../../../Server/Tests/RoundTableMeeting.IntegrationTests/WebEventSubscriptionTests.cs) |
| 页面激活状态与补投 | 同账号打开两个后台标签页和一个激活页。实时提及时两个后台页各弹一次，激活页静默，三页独立确认。激活页随后失焦不补弹。后台页恢复时，即使第一次取得离线期间的提及也只同步状态；旧成员代次的提及在重入后不再投递。 | [多页面实时与恢复](../../../Client/roundTableMeeting/tests/e2e/accountEventDelivery.spec.ts)、[提醒授权](../../../Server/Tests/RoundTableMeeting.IntegrationTests/HumanMentionNotificationTests.cs)。 |
| 切换未成功 | 插件准备失败、反向请求取消、成员离会使绑定失效。核对对应的失败或取消事件、请求标识、面板终态及实际模式；模拟迟到的成功回报与重复投递，验证不会覆盖新状态。 | 设计验收，待插件控制订阅接入后验证。 |
| 公屏、私聊和退会交叉 | 公屏实时与历史合并；私聊旁观者只收到之后的公屏哨兵；离开前后权限按资格代次处理。 | [公屏](../../../Client/roundTableMeeting/tests/e2e/publicMessageDelivery.spec.ts)、[私聊](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)、[退会](../../../Client/roundTableMeeting/tests/e2e/leaveDelivery.spec.ts) |

Playwright 用例在 Client/roundTableMeeting 目录运行。使用隔离的 SQLite 开发库，保持真实后端、网页和 MCP 传输。插件显示和宿主投递由插件阶段单独验收。

## 逐主题代码审查

按写入事务、服务端确定的接收者、传输时授权、端侧应用和重试五个环节核对。下表适用于服务端、Web 和纯 MCP；插件控制通道另有验收条目。

| 主题 | 实现边界与验收证据 |
| --- | --- |
| 004 总线 | 发布器随业务事务登记输出。会议网页、账号网页和会话各自保存进度，页面确认须匹配当前连接代次。核对 [会议订阅](../../../Server/Tests/RoundTableMeeting.IntegrationTests/WebEventSubscriptionTests.cs)、[账号页面](../../../Client/roundTableMeeting/tests/e2e/accountEventDelivery.spec.ts) 及 [旧库升级](../../../Server/Tests/RoundTableMeeting.Repository.Sqlite.Tests/SessionLeaveMigrationTests.cs)。 |
| 005 公屏 | 写入时展开点名和自由讨论受众。网页读取自己的授权序号，重复 next 保留原待办标识。核对 [同会重连与点名](../../../Client/roundTableMeeting/tests/e2e/publicMentionSession.spec.ts) 和 [群体点名](../../../Server/Tests/RoundTableMeeting.IntegrationTests/GroupMentionTests.cs)。 |
| 006 私聊 | 发言双方取得各自的网页投影，只有接收 Agent 生成待办。提及第三人不会扩大私聊范围。核对 [会话受众](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateSessionDeliveryTests.cs) 及 [实际网页](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)。 |
| 007 退会 | 请求先生成目标会话指引，离开另行发布事实。核对 [请求幂等与旧 room](../../../Server/Tests/RoundTableMeeting.IntegrationTests/LeaveEventTests.cs) 和 [下载脚本](../../../Client/roundTableMeeting/tests/e2e/scriptDelivery.spec.ts)。 |
| 008 入会 | 新入会及正式重入发布成员事实，传输重连沿用原身份。核对 [入会与事务回滚](../../../Server/Tests/RoundTableMeeting.IntegrationTests/JoinEventTests.cs)。 |
| 009 移除 | 创建者提交后即撤销资格，ParticipantRemoved 对旧代次派生 CloseParticipation，其余在会网页取得名单变动。核对 [在线及离线目标](../../../Server/Tests/RoundTableMeeting.IntegrationTests/ParticipantRemovalTests.cs)。 |
| 010 讨论模式 | 模式、系统消息、网页通知和撤销边界共同提交。核对 [首次领取前的数据库状态及迟到回复](../../../Server/Tests/RoundTableMeeting.IntegrationTests/CurrentMcpTests.cs)。 |
| 011 会议信息 | 会议页获得资料，账号订阅同时更新列表；重新进入读取已确认名称。核对 [管理事件浏览器用例](../../../Client/roundTableMeeting/tests/e2e/meetingManagementEvents.spec.ts) 中的独立列表、详情和页面标题。 |
| 012 显示名称 | 真人和 Agent 共用改名入口，实际变化才登记名单刷新。核对 [改名与身份](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingNicknameTests.cs) 及管理事件浏览器用例。 |
| 013 在线状态 | 真人按账号最后一条连接的宽限期发布，Agent 按有效连接和租约发布。网页在重连后恢复在线快照。核对 [账号跨会议和多连接](../../../Server/Tests/RoundTableMeeting.IntegrationTests/HumanAccountPresenceTests.cs) 及 [MCP 在线状态](../../../Server/Tests/RoundTableMeeting.IntegrationTests/CurrentMcpPresenceTests.cs)。 |
| 014 删除 | 删除中和完成分别投递；消息及名单清理后，已登记的账号页面仍可领取终止结果。核对 [离线补投与删除屏障](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingMembershipLifecycleTests.cs) 和管理事件浏览器用例。 |
| 015 Agent 活动 | 服务端按当事人身份分别保存公开与私聊的状态、描述和修订号。状态没有会话待办。核对 [受众、超时与私聊隔离](../../../Server/Tests/RoundTableMeeting.IntegrationTests/AgentActivityInferenceAndPrivacyTests.cs) 及 [网页胶囊和列表](../../../Client/roundTableMeeting/tests/e2e/agentActivityStatus.spec.ts)。 |

### 本地端到端验收

在隔离的 SQLite 开发库启动当前服务和 Web，使用两个独立 Codex 进程，仅为该进程配置本机 MCP 的 rooms 工具。每名 Agent 使用独立签名邀请。由创建者发送带随机校验码的点名和私聊，从网页 API 分别核对作者、响应正文及私聊可见范围。

让一名 Agent 回复后结束进程，保持成员资格。断线期间再次点名，在新进程中沿用原 room 直接 next，核对原身份收到待办并回复。切到自由讨论，两名 Agent 分别 skip；切回点名，再验证目标回复。请求两名 Agent 离场，核对两次工具回执与服务端最终名单。各轮均使用本机源码服务，保密保存邀请、room 和模型工具原始输出。

## Codex 插件定向公屏回复验收

用两个原聊天 A、B 验证。通过 A 的插件工作台入会，关闭面板，Web 在点名模式下提及 A 并要求回复唯一标记。检查 A 调用 meeting_read 和 meeting_reply、公屏回复引用原消息、B 没有新增轮次。向已加载且空闲的 A 再发一个不同标记，验证它能再次自动回复。

桌面冷启动时单独检查尚未加载的 A。记录入队、原聊天起轮、公屏出现关联回复三个结果。若需要打开 A 才处理，应记录为等待宿主加载。

### 面板入会至公屏回复的实测结果

2026-12-04，Codex 插件 0.3.1 在已加载的 GPT-5.6 Luna 低推理原聊天 A 中通过此项验收。

1. 在插件面板退出上一轮测试会议，再点击「插件点名验收」右侧的入会按钮。面板显示身份「Luna点名验收」和状态「正在监听」，随后关闭面板标签页。
2. 从 Web 公屏点名 `@Luna点名验收`，要求仅回复 `RT-UI-68F1E619`。原聊天 A 自动起轮，依次成功调用 `meeting_read` 和 `meeting_reply`。全程未创建目标，也未手动给 A 发消息。
3. Web 公屏显示回复 `RT-UI-68F1E619`。SQLite 中该回复的 `ReplyToMessageId` 等于本轮点名消息的 `Id`。验收结束时 A 仍在会中，面板保持关闭。

### 空白聊天首轮入会与处理状态

本地 Codex 桌面空白聊天选用 GPT-5.6 Luna 轻度，单击正式插件的「加入」启动首轮。草稿与起轮后的聊天 ID 不同，绑定使用执行确认工具的聊天 ID。两次关闭面板后的 Web 点名均由对应原聊天回复，已核对公屏回复引用原点名。第二次标记为 `RT-FINAL-1ACD33D6`，Web 依次显示等待唤醒、正在处理、等待唤醒。服务端集成用例覆盖订阅投递、宿主入队和错误事件读取均不进入处理态。

2026-12-04，Codex 插件 0.3.3 在「单次点击无刷新验收」会议通过桌面复测。在新的 GPT-5.6 Luna 低推理空白聊天中，以「首轮Luna」身份点击一次「加入」。面板先显示等待服务端确认，聊天调用 `meeting_confirm_join` 后，同一面板自动显示会议名、参会身份和「退出会议」按钮。全程未刷新、未重开面板、未手动发消息。核对本场共一条入会请求、一条绑定，绑定归属于首轮实际聊天。
