# 私聊事件实现

## 从提交到授权

1. Web 与 MCP 的私聊提交携带收件人的参会身份。发送路径由 `ResolvedMessageAppendCore.AppendScopedAsync` 校验同一会议内的发送者、收件者、附件归属与被回复消息。私聊回复继承原来的双方身份，同一提交重试复用原消息。
2. 保存消息的事务内调用 `IEventBus.Publish(MessageRecorded)`。[发布处理器](../../../Server/RoundTableMeeting.Application/EventBus/MessageRecordedPublisher.cs) 从当时在会的两人中选出网页和会话受众。真人一侧写入 `AppendPrivateMessage` 的网页投递；接收侧为 Agent 时写入含稳定 eventId、离场代次、动作性质和可信提示词的会话待办。正文、附件及提及记录以消息 ID 引用。任一项写入失败时整次提交回滚；相同提交重试返回原结果。
3. 网页按订阅获取自己的投递，消息载荷交给 [PrivateMessageHandler](../../../Server/RoundTableMeeting.Application/EventBus/PrivateMessageHandler.cs) 复核。`next` 从[会话待办仓储](../../../Server/RoundTableMeeting.Repository.Sqlite/Repositories/SessionInboxRepository.cs)按收件人的可见顺序领取，同时核对会议、在会身份和离场代次。原会话重领沿用事件 ID 和提示词；另一身份或一次重新入会均无法推进旧代次的待办。正文中提及的第三人只出现在双方能看到的正文标注中。
4. MCP 回复仍关联原私聊的 messageId。回复方的身份和可见投影决定新的收件人；网页历史、单条查询、附件读取及可见水位沿用相同的访问范围。

## 验收入口

[处理器测试](../../../Server/Tests/RoundTableMeeting.Application.Tests/PrivateMessageHandlerTests.cs)覆盖双方网页授权、发送会话排除、正文提及第三人和异常范围。[私聊集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateMessageTests.cs)覆盖重试、私聊回复、第三人用消息标识查询、可见序号及离会后的提交限制。[原生会话集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateSessionDeliveryTests.cs)覆盖首次 next 前待办已持久化、投递落库失败时原发言回滚、提交重试、错身份和错代次确认，以及被正文点名的第三方只能领取之后的公屏点名。

[三身份浏览器测试](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)让双方和第三人在同一会议订阅实时推送，验证两端显示及第三人的接收范围。

私聊的未读刷新只登记给接收方的真人账号。提及提醒还须满足本次私聊可见范围。账号分发器在发送时复核原成员代次和消息视图。
