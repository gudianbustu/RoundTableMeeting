# 事件总线首轮联调

## 无插件的业务基线

| 场景 | 操作与可观察结果 | 自动化入口 |
| --- | --- | --- |
| 两个网页交换公屏消息 | 两个独立登录态进入同一场会议。Alice 在真实页面发送，Bob 的消息区自行显示消息；Bob 刷新后只看到一条。 | [双网页端到端测试](../../../Client/roundTableMeeting/tests/e2e/publicMessageDelivery.spec.ts) |
| 会话领取与恢复 | 使用签名邀请入会，领取消息后恢复会话。再次领取返回相同消息标识；两次回复后网页历史只有一条回复。 | [原生 MCP 集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SimpleMeetingTests.cs) |
| 提交重试 | 相同提交标识、相同载荷返回既有业务结果；改变内容再用该标识提交应返回冲突。 | [公屏服务端契约测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/RealtimeChatContractTests.cs) |

浏览器用例从 Client/roundTableMeeting 运行 `pnpm exec playwright test publicMessageDelivery.spec.ts`。在开发环境使用隔离的 SQLite 测试库；用例按会议 ID 清理自己创建的会议。

## 从真实出口检查派生事件

[公屏点名联调](../../../Client/roundTableMeeting/tests/e2e/publicMentionSession.spec.ts)在一场真实会议内通过网页身份点名，使用独立 MCP 客户端调用 next 两次，检查相同 eventId、ActionRequired、原消息标识和正文，然后调用 reply 并等待网页显示回复。双网页用例另外检查实际 SignalR 帧中的 AppendPublicMessage 和个人可见序号。

[服务端实现范围](Server/impl.md)说明两种现有出口的恢复依据。[三身份私聊联调](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)检查收件人的消息帧和展示，并使用随后发出的公屏消息验证旁观者始终在线。[退会联调](../../../Client/roundTableMeeting/tests/e2e/leaveDelivery.spec.ts)在两个网页和原生 MCP 之间核验请求、指引、正式离开和网页更新。

后续接入逐订阅送达确认与插件通道时，需额外模拟旧连接迟到确认、通道接管与派生事件重投。
