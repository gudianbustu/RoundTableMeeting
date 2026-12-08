# 入会、消息发布与投递实现

## 事务内确定事实和受众

准入和发言入口在本身的业务事务中调用 `IEventBus.Publish(fact)`。总线按具体事实查找 `IEventPublisher<TFact>`；发布处理器登记出站行，事务所有者统一提交。构造具体出站载荷时可调用 `Project<TFact,TOutput>`。相同业务提交命中原有回执时直接返回，写入派生项失败会让业务事务一起回滚。[总线入口](../../../../Server/RoundTableMeeting.Application/EventBus/MeetingEventBus.cs)

| 输入事实 | 受众与持久化结果 |
| --- | --- |
| ParticipantJoined | 创建者自动入会、首次准入或正式重入产生一条 MeetingJoinFact；按当时的在会人类身份生成 UpdateParticipant。无传输连接的成员仍可成为接收者。资格恢复与重复打开页面见 [008 入会实现](../../008-成员入会事件/impl.md)。 |
| MessageRecorded | [发布处理器](../../../../Server/RoundTableMeeting.Application/EventBus/MessageRecordedPublisher.cs)将同一事务中的成员和消息事实交给会议扩展。扩展返回网页受众和事件类型。发布处理器核验在场身份，通过核心成员记录解析账号，并在消息事务内登记 WebEventTargets 和 AccountEventTargets。会议扩展按受众生成待办并写入自己的发件箱。核心按 eventId 核对回执，在同一次提交中登记 SceneDeliveryReceipts 和有资格领取的 SessionInboxEntries。系统通知只产生网页侧投递，私聊只涉及双方。 |

WebEventTargets 保存接收者、成员代次、来源、类型和授权业务引用。Web 展示和会话处理同一发言有不同的 eventId。网页投递的 visibleSequence 来自该身份的消息视图，数据库内部派发顺序不向客户端暴露。消息正文和附件仍从授权视图读取。账号未读和人类提及由同一消息事实派生，保存在 AccountEventTargets。

## 网页登记、重连与确认

1. 认证网页用页面自己的 subscriptionId 调用 SubscribeMeeting。服务端从登录身份取得会议成员，登记订阅和当前连接代次，再取得授权快照水位。新页面从快照建立名单和历史；同一页面重连沿用原订阅和已确认的位置。
2. [网页分发器](../../../../Server/RoundTableMeeting/RealtimeChat/WebEventDispatcher.cs)只向活动连接投递。它从当前有效订阅读取最早未确认项，复核会议和资格，发送带原 eventId 和该连接代次的 meetingEvent。页面应用消息或成功刷新名单后调用 AcknowledgeEvent。未确认的输出仍可重投。
3. [订阅存储](../../../../Server/RoundTableMeeting.Repository.Sqlite/Repositories/WebEventSubscriptions.cs)按会议、身份和页面分别保存确认位置。新连接凭该页面先前登记的连接代次接手续投。若订阅已经登记、响应却在断线时丢失，网页用本页尝试过的代次恢复绑定。服务端仅接受当前代次对已出示事件的确认。另一个标签页独立确认；重新入会后的成员代次从新快照开始。

## 原生 MCP 的领取与业务确认

原生 MCP 的 next 空闲最多等待 30 分钟，检测到该会话的待办即返回；等待中继续在服务端检查收件箱并续租，客户端断开或取消时停止等待。各宿主的圆桌 MCP 工具调用超时设为 31 分钟。POST 的 SSE 响应立即发送响应头，空闲等待期间每分钟发送 SSE 注释以保持连接。注释不产生会议事件，也不完成工具调用；开发代理透传响应头和数据流。插件来信检查在 wait=true 时复用同一等待上限，wait=false 时立即检查一次。

签名准入返回私有 room。恢复原绑定沿用成员代次及收件箱。next 通过 [IEventBus.Sessions 的实现](../../../../Server/RoundTableMeeting.Application/EventBus/SessionEventSubscriptions.cs) 在该身份的持久化待办中领取消息；发送事务已经决定是否点名、是否可选。领取时复核资格和可见范围，按原有话题规则合并可选发言。重复领取沿用原 eventId 和业务 messageId。reply 与 skip 使用实际领取的事件集合更新处理进度；断连后可恢复已保存的确认操作。阅读历史使用独立查询。[原生会话入口](../../../../Server/RoundTableMeeting/AgentCollaboration/SimpleMeetingTools.cs)

## 上线范围

SQLite 持久化包括入会事实、网页目标、网页订阅、消息待办、退会指引、账号事件和账号页面订阅。默认会议拆库时清理旧消息及其待办和通知。账号通知游标保留，新的场景事件从扩展提交后开始投递。控制待办保存在 SessionLeaveDeliveries。升级为旧库中仍有效的退会请求补建待办，并撤销已越过点名模式边界的旧可选接话。AccountPageSubscriptions 按账号及页面分别记录未读、提醒和删除状态的投递进度。WebEventTargets 的状态载荷保存各接收者有权获得的公开或私聊投影；重连以新快照覆盖旧状态。

## 网页账号订阅与状态投递

每个标签页生成独立 subscriptionId，复用本页同一账号的 SignalR 连接。账号分发器在当前会议读租约内重新核对收件人及成员代次，私聊通知还须有对应的消息视图。未读更新带接收人的可见序号；人类提及只带会议和消息引用。网页成功应用后确认。页面失焦或隐藏时，仅实时首投可以弹出已获授权的通知；失败重试和断线补投静默。

会议资料更新也送往账号订阅，以刷新未打开本场的列表页。删除开始及完成的账号输出独立于消息外键，清理结束后仍可领取。成员在线和活动投影只进入会议网页订阅，状态快照水位与未确认的消息进度分别维护。

## 游标读取

低层 read_messages／wait_messages 以游标分页；启用定向筛选时以当前成员代次的持久化待办取得消息及其用途。历史读取仍按身份的可见消息分页。
