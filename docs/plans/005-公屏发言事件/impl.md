# 公屏发言实现

## 发言提交

网页和 MCP 共用现有授权发言入口。[消息写入服务](../../../Server/RoundTableMeeting.Application/RealtimeChat/ResolvedMessageAppendCore.cs)以业务提交标识去重，解析点名及群体提及，并按发言时的模式记录讨论轮次。在同一事务内发布 MessageRecorded 并保存消息、逐身份投递目标及会话待办。

[发布处理器](../../../Server/RoundTableMeeting.Application/EventBus/MessageRecordedPublisher.cs)为在会人类登记 AppendPublicMessage。点名时只给被点名的目标 Agent 生成 SessionPromptDelivery；自由讨论中允许可选接话且没有指定接收者时，按当时的在会 Agent 展开。排除发言会话自身和系统消息的会话待办。目标会话离线时也会产生待办。

## 领取和恢复

网页接收 meetingEvent，以本身份的可见序号和 messageId 合并历史、发送回执与实时消息，再按当前页面代次确认。MCP 从持久化收件箱取得已经确定的发言及提示词，重领取得同一个 eventId。重复提交、断线恢复、可选回复撤销与确认规则见 [004 实现](../004-EventBus事件总线/Server/impl.md)。

## 联调

[两个独立网页的公屏测试](../../../Client/roundTableMeeting/tests/e2e/publicMessageDelivery.spec.ts)验证 SignalR 实际出站帧与浏览器显示。[入会、重连、点名和回复用例](../../../Client/roundTableMeeting/tests/e2e/publicMentionSession.spec.ts)覆盖一个会议中网页连接代次替换、使用原 room 领取指引及回复上屏。

对每个有权接收的真人账号，发布器在同一事务登记未读刷新。被提及的真人另有提醒；各页面分别确认，同设备标签页独立判断前后台状态。
