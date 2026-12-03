# 入会、重连与消息投递验收

| 场景 | 可观察结果 | 用例 |
| --- | --- | --- |
| 初次入会、重试、正式重入 | 创建者、人类和 Agent 发布的事实与本次成员修订一一对应；重复入会和连接恢复不新增事实；故意使目标写入失败时准入事务一并回滚。 | [入会事实与授权范围](../../../Server/Tests/RoundTableMeeting.IntegrationTests/JoinEventTests.cs)、[网页接收入会更新](../../../Client/roundTableMeeting/tests/e2e/joinDelivery.spec.ts) |
| 目标尚未调用 next | 提交点名后，在 SQLite 中检查目标会话项、用途和 ID，未被点名会话没有对应项；派生项写入失败不产生半条业务消息。 | [服务端投递与回滚](../../../Server/Tests/RoundTableMeeting.IntegrationTests/PrivateSessionDeliveryTests.cs)、[会话待办](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SimpleMeetingTests.cs) |
| 浏览器重连与 MCP 领取 | 同一场会议、同一个网页订阅，实际断开 SignalR；在首次重连登记成功后丢弃订阅响应并再次断开，验证网页仍可接续原订阅。确认代次变化，提交点名；会话复用 room、重复领取同一 ID 并回复，网页接收和确认回复。 | [完整链路](../../../Client/roundTableMeeting/tests/e2e/publicMentionSession.spec.ts) |
| 两个网页分别确认 | 第一个页面未确认时，其重连可重领；旧连接、其他身份、跳过当前项及未领取项的确认无法推进本页。另一个标签页可以拥有不同位置。 | [订阅隔离与恢复](../../../Server/Tests/RoundTableMeeting.IntegrationTests/WebEventSubscriptionTests.cs) |
| 页面激活状态与补投 | 同账号打开两个后台标签页和一个激活页。实时提及时两个后台页各弹一次，激活页静默，三页独立确认。激活页随后失焦不补弹。后台页恢复时，即使第一次取得离线期间的提及也只同步状态；旧成员代次的提及在重入后不再投递。 | 设计验收，待账号提醒接入后验证。 |
| 切换未成功 | 插件准备失败、反向请求取消、成员离会使绑定失效。核对对应的失败或取消事件、请求标识、面板终态及实际模式；模拟迟到的成功回报与重复投递，验证不会覆盖新状态。 | 设计验收，待插件控制订阅接入后验证。 |
| 公屏、私聊和退会交叉 | 公屏实时与历史合并；私聊旁观者只收到之后的公屏哨兵；离开前后权限按资格代次处理。 | [公屏](../../../Client/roundTableMeeting/tests/e2e/publicMessageDelivery.spec.ts)、[私聊](../../../Client/roundTableMeeting/tests/e2e/privateMessageDelivery.spec.ts)、[退会](../../../Client/roundTableMeeting/tests/e2e/leaveDelivery.spec.ts) |

Playwright 用例在 Client/roundTableMeeting 目录运行。使用隔离的 SQLite 开发库，保持真实后端、网页和 MCP 传输。插件显示和宿主投递由插件阶段单独验收。
