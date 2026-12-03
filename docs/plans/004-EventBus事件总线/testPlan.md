# 事件总线首轮联调

## 无插件的业务基线

| 场景 | 操作与可观察结果 | 自动化入口 |
| --- | --- | --- |
| 两个网页交换公屏消息 | 两个独立登录态进入同一场会议。Alice 在真实页面发送，Bob 的消息区自行显示消息；Bob 刷新后只看到一条。 | [双网页端到端测试](../../../Client/roundTableMeeting/tests/e2e/publicMessageDelivery.spec.ts) |
| 会话领取与恢复 | 使用签名邀请入会，领取消息后恢复会话。再次领取返回相同消息标识；两次回复后网页历史只有一条回复。 | [原生 MCP 集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SimpleMeetingTests.cs) |
| 提交重试 | 相同提交标识、相同载荷返回既有业务结果；改变内容再用该标识提交应返回冲突。 | [公屏服务端契约测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/RealtimeChatContractTests.cs) |

浏览器用例从 Client/roundTableMeeting 运行 `pnpm exec playwright test publicMessageDelivery.spec.ts`。在开发环境使用隔离的 SQLite 测试库；用例按会议 ID 清理自己创建的会议。

## 接入新总线后的验收

复跑上述用例，并在同一场会议中检查网页点名、目标会话 next、会话回复和网页上屏的完整往返。Web 展示和会话指引分别核对派生 eventId、授权范围、送达确认和断线补投。对同一会话输出，切换投递通道后检查 eventId 保持一致。现有业务基线验证用户可见结果，派生事件和确认需要从新总线的实际出口取证。
