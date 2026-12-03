# 私聊事件实现

## 从提交到授权

1. Web 与 MCP 的私聊提交携带收件人的参会身份。发送路径由 `ResolvedMessageAppendCore.AppendScopedAsync` 校验同一会议内的发送者、收件者、附件归属与被回复消息。私聊回复继承原来的双方身份，同一提交重试复用原消息。
2. 保存消息及其可见投影后，接收者按自己的可见序号读取。实时消费者从持久化的可见投影选取仍在会的身份。第三人在正文中被提及时，提及范围只影响双方看到的正文标注。
3. [PrivateMessageHandler](../../../Server/RoundTableMeeting.Application/EventBus/PrivateMessageHandler.cs) 复核待派生事件的实际消息范围。网页投影派生 `AppendPrivateMessage` 给双方；[PrivateSessionMessageHandler](../../../Server/RoundTableMeeting.Application/EventBus/PrivateSessionMessageHandler.cs) 复用同一授权规则，为收件会话派生 `SessionPromptDelivery`。两类处理器按事实类型与完整出站类型分别注册，总线在当前服务作用域中解析。系统发言、缺失收发身份、双方相同以及越权目标都以同一错误拒绝，错误内容不含正文或参会身份。当前订阅与会议成员资格由各投递入口复核。
4. MCP 回复仍关联原私聊的 messageId。回复方的身份和可见投影决定新的收件人；网页历史、单条查询、附件读取及可见水位沿用相同的访问范围。

## 验收入口

[处理器测试](../../../Server/Tests/RoundTableMeeting.Application.Tests/PrivateMessageHandlerTests.cs)覆盖双方网页授权、发送会话排除、正文提及第三人和异常范围。[私聊集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateMessageTests.cs)覆盖重试、私聊回复、第三人用消息标识查询、可见序号及离会后的提交限制。[原生会话集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateSessionDeliveryTests.cs)覆盖私聊指引的类型与稳定事件标识，以及被正文点名的第三方只能领取之后的公屏点名。

[三身份浏览器测试](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)让双方和第三人在同一会议订阅实时推送，验证两端显示及第三人的接收范围。
