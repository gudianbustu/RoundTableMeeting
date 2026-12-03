# 公屏发言实现

## 保存与分发

发言沿用现有会议消息入口。提交标识用于重试，业务消息和需要分发的记录由同一事务保存。分发器领取记录后，[实时广播消费者](../../../Server/RoundTableMeeting/RealtimeChat/RealtimeMessageBroadcastConsumer.cs)重新核对会议和参与状态。它按每个有效成员的可见投影读取消息，再调用 IEventBus.ProjectWebMessage。收件人的可见序号来自该成员的投影。

有活动连接的网页通过 SignalR 的 meetingEvent 收取 AppendPublicMessage。eventId 由会议、消息、接收身份和出站类型确定；同一身份的多个标签页可收到同一事件，分别更新自己的页面。payload 保留服务端映射的消息、提及、引用及附件字段。

## 网页处理与恢复

[会议订阅](../../../Client/roundTableMeeting/src/features/meetingWorkspace/api/meetingChatConnection.ts)核对当前会议、派生类型、事件标识和个人序号后，将消息交给工作区。工作区按 messageId 合并提交回执、实时消息与历史。断线重连时，使用订阅水位读取授权历史；遇到无法处理的会议事件也重新同步订阅。当前网页恢复依据消息历史和个人水位，逐标签页的持久化送达确认仍属于 004 后续工作。

## 联调

[两个独立网页的公屏测试](../../../Client/roundTableMeeting/tests/e2e/publicMessageDelivery.spec.ts)等待接收者订阅就绪，检查真实 SignalR 帧的出站类型、事件标识、会议与可见序号，核对消息显示及重开后的历史去重。网页载荷校验使用[协议映射单测](../../../Client/roundTableMeeting/src/features/meetingWorkspace/api/meetingChatConnection.test.ts)。纯 MCP 通过同一总线领取自己的 SessionPromptDelivery，网页和会话使用各自的派生标识。
