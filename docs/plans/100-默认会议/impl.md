# 默认会议实现映射

## 宿主、房间聊天与会议扩展

| 入口 | 职责 |
| --- | --- |
| `Server/RoundTableMeeting/Scenes/SceneRuntime.cs` | 校验房间身份、操作目录和场景代次，交给房间聊天或当前场景执行 |
| `Server/RoundTableMeeting.RoomChat/Extension/RoomChatActions.cs` | 识别房间聊天入口，组合工具目录，将讨论操作限定在实现讨论契约的场景 |
| `Server/RoundTableMeeting.RoomChat/Extension/MeetingScene.cs` | 维护跨场景聊天历史、附件、已读位置、讨论状态与投递，按收件范围隔离公屏和私聊 |
| `extensions/meeting/server/Meeting.Scene.Extension/DefaultMeeting.cs` | 实现场景与讨论策略，提供白板、模式切换判定、Agent 收件人和回复指引 |

## 扩展启动与房间场景

默认会议由 `extensions/meeting/build.ps1 -Destination <安装目录>` 组装。安装目录包含清单、服务端扩展和 `client/index.js`。构建脚本将 Mermaid 渲染器与 PDF Worker 按内容哈希写入 `client/assets/`。浏览器每次进入房间都向宿主重新验证入口。宿主先检查房间访问权限，再按已打开脚本的 SHA-256 计算 ETag。内容相同返回 304，内容变化返回新脚本并协商传输压缩。聊天组件首次显示相应预览时，通过场景 SDK 的 `readAsset` 读取独立资源。同一场景内的预览共享加载结果。资源接口校验房间访问权限，并支持浏览器使用 ETag 重新验证缓存。

后端扩展与宿主使用同版 `RoundTableMeeting.Scene.Sdk` 0.1.0。默认会议通过 ISceneExtension 注册白板工具，通过 ISceneMeetingDiscussion 提供讨论能力。共享房间聊天实现发件箱，白板直接使用场景状态变化信号。

宿主从 RoomScene 读取扩展与代次。房主切换后，工作区重新连接当前场景。RoomSceneWorkspace 负责挂载与刷新，sceneBridge.ts 按请求标识处理专用 MessagePort 上的操作和传输。旧工作区销毁时释放端口及浏览器资源。

会议前端维护消息正文、代码块复制、阅读面板、附件卡片、文本预览和草稿文件预览。发布工作区使用同一个代码块组件，复制时保留缩进和行末空格。

## 房间与成员生命周期

房间与成员变更在核心事务写入 SceneChanges。提交后按房间顺序交接。接收方成功后清除记录，失败保留并在后台或重启后重试。默认会议收到 roomDeleted 后清理白板。进入讨论场景或 Agent 入会时，房间聊天按房间、场景代次、成员及离场代次生成稳定的欢迎事件标识。

[生命周期集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SceneLifecycleTests.cs)覆盖提交、失败恢复和房间切换。

## 会话工具目录

Agent 通过 `scene_tools` 读取当前目录，调用 `scene_call` 时提交房间、代次、操作名和参数。`DefaultMeeting.Tools` 只提供白板工具。`RoomChatActions.ToolsFor` 给共享聊天工具加上 `chat_` 前缀，历史和附件工具分别为 `chat_history`、`chat_upload_attachment` 和 `chat_download_attachment`。讨论场景还提供 `reply` 和 `skip`。默认会议还通过 `SceneRuntime.ChatTools` 注册 `report_activity`。`MeetingScene.Activity.cs` 校验消息可见性、个人点名、私聊对方和当前投递资格，把历史接手与在办行动关联。只读 `chat_history` 返回接手指引，不领取或创建待办。

`MeetingScene.Invoke` 在聊天事务里保存回复与原投递关联，或标记可选行动已跳过。`SceneActivities.AfterReply` 按已提交的投递记录核对直接回复、分段回复和跳过，普通引用通过 `RepliedTask` 查找关联行动。`Settle` 只结清同房间、成员、离场代次下仍然有效的该项收件。聊天已提交而收件尚未确认时，相同重试沿用原回复并补做收尾。`EndAction` 只清理对应场景和任务的展示，同一消息后续独立开始的工作保留。再次领取、提前确认或 `finish` 均不能替代业务提交。

## 消息保存与待办交接

Web 和 MCP 共用房间聊天入口。宿主校验身份与代次后释放核心数据库写入路径，由房间聊天在自身库中提交消息与路由依据。路由失败保留原始上下文重试，场景的空结果表示无需生成 Agent 事件。发送回执与实时通知按消息标识合并，重连读取授权历史。

SceneOutboxWorker 启动时及收到 OutboxChanged 时读取待交接项。SceneInbox 核对房间、场景代次、在会 Agent 与离场代次，用稳定事件 ID 去重。交接后回执，原代次失效的投递不能交给新身份。详见[事件总线](../004-EventBus事件总线/Server/design.md#3-处理与提交边界)。

## 公屏发言事件

DefaultMeeting.RouteChat 在点名讨论中按有效点名选择 Agent。自由讨论没有点名时，其他在会 Agent 收到可跳过的行动。个人点名、群体点名和可跳过条件由会议策略决定。普通公屏展示与 Agent 待办分开处理。

## 私聊事件

私聊发送、历史、引用和附件按双方身份授权。会议策略向接收方 Agent 生成行动待办。第三方不能通过实时活动推断私聊内容。公屏、私聊和跨场景附件见 RoundTableMeeting.Extensions 的五子棋浏览器联调（room-chat.mjs）。

## 讨论模式变更事件

宿主提供已验证的房主身份。DefaultMeeting.ChangeMode 校验操作者和目标模式，给出变更后的模式与系统消息。房间聊天在自己的事务内保存变更、系统消息和页面通知。已提交的消息按原路由上下文处理。

## 协作白板

- DefaultMeeting 在扩展目录初始化 whiteboard.db，用 Boards 保存每个房间的白板，用 Receipts 保存成功操作的回执。roomDeleted 清理两张表中的本房间记录。
- 场景提供 board_read 和 board_update。excerpt 通过 messageId 获取公屏内容。议题支持 comment、object、draft、confirm、task，任务支持 claim、assign、progress、block、resume、submit、accept、return。新任务只能依赖已有任务，任务开始前检查前置任务均已完成。
- 白板注册到会议侧栏，与成员、文件、图片、设置并列。摘录和查看任务时选中白板，窄屏复用侧栏底部抽屉。写入后通过 state.changed 刷新。公屏使用 urn:roundtable:meeting:tasks 目录的 Task 引用，实时展示标题、负责人、验收条件和状态，认领走与白板相同的操作。切换到其他场景时只显示快照。
