# 入会、消息发布与投递实现

## 事务内确定事实和受众

准入和发言入口在本身的业务事务中调用 `IEventBus.Publish(fact)`。总线按具体事实查找 `IEventPublisher<TFact>`；发布处理器登记出站行，事务所有者统一提交。构造具体出站载荷时可调用 `Project<TFact,TOutput>`。相同业务提交命中原有回执时直接返回，写入派生项失败会让业务事务一起回滚。[总线入口](../../../../Server/RoundTableMeeting.Application/EventBus/MeetingEventBus.cs)

| 输入事实 | 受众与持久化结果 |
| --- | --- |
| ParticipantJoined | 创建者自动入会、首次准入或正式重入产生一条 MeetingJoinFact；按当时的在会人类身份生成 UpdateParticipant。无传输连接的成员仍可成为接收者。资格恢复与重复打开页面见 [008 入会实现](../../008-成员入会事件/impl.md)。 |
| MessageRecorded | [发布处理器](../../../../Server/RoundTableMeeting.Application/EventBus/MessageRecordedPublisher.cs)读取同一事务中的成员、发送者、提及和讨论轮次。网页目标保存在 WebEventTargets。目标会话、成员代次、稳定 eventId、用途、可信指引和授权的消息引用保存在 SessionInboxEntries。系统通知只产生网页目标，私聊只涉及双方。 |

WebEventTargets 保存接收者、成员代次、来源、类型和授权业务引用。Web 展示和会话处理同一发言有不同的 eventId。网页投递的 visibleSequence 来自该身份的消息视图，数据库内部派发顺序不向客户端暴露。消息正文和附件仍从授权视图读取。账户级未读及提及提示保留各自的通知入口。

## 网页登记、重连与确认

1. 认证网页用页面自己的 subscriptionId 调用 SubscribeMeeting。服务端从登录身份取得会议成员，登记订阅和当前连接代次，再取得授权快照水位。新页面从快照建立名单和历史；同一页面重连沿用原订阅和已确认的位置。
2. [网页分发器](../../../../Server/RoundTableMeeting/RealtimeChat/WebEventDispatcher.cs)只向活动连接投递。它从当前有效订阅读取最早未确认项，复核会议和资格，发送带原 eventId 和该连接代次的 meetingEvent。页面应用消息或成功刷新名单后调用 AcknowledgeEvent。未确认的输出仍可重投。
3. [订阅存储](../../../../Server/RoundTableMeeting.Repository.Sqlite/Repositories/WebEventSubscriptions.cs)按会议、身份和页面分别保存确认位置。新连接凭该页面先前登记的连接代次接手续投。若订阅已经登记、响应却在断线时丢失，网页用本页尝试过的代次恢复绑定。服务端仅接受当前代次对已出示事件的确认。另一个标签页独立确认；重新入会后的成员代次从新快照开始。

## 原生 MCP 的领取与业务确认

签名准入返回私有 room。恢复原绑定沿用成员代次及收件箱。next 通过 [IEventBus.Sessions 的实现](../../../../Server/RoundTableMeeting.Application/EventBus/SessionEventSubscriptions.cs) 在该身份的持久化待办中领取消息；发送事务已经决定是否点名、是否可选。领取时复核资格、可见范围及可选讨论的撤销状态，按原有话题规则合并可选发言。重复领取沿用原 eventId 和业务 messageId。reply 与 skip 使用实际领取的事件集合更新处理进度；断连后可恢复已保存的确认操作。阅读历史使用独立查询。[原生会话入口](../../../../Server/RoundTableMeeting/AgentCollaboration/SimpleMeetingTools.cs)

## 上线范围

SQLite 迁移新增入会事实、网页目标、网页订阅和会话待办四表。升级保留旧库业务历史；新发布的事实从升级后开始登记，不追溯生成历史待办。当前接通网页和纯 MCP 的入会及发言链路。退会、模式切换及其他管理事件按各自主题推进；插件订阅和通道接管另行接入。
