# 退会事件实现

## 从网页请求到会话离场

1. 工作台向本场成员的 `control/leave` 入口提交请求。服务端在事务内核对请求方仍在会、目标仍是本场 Agent，且请求方是创建者或该 Agent 的邀请人。成员记录保存退会请求和标识；重试同一待处理请求复用该标识。
2. 在该事务内发布 AgentLeaveRequested，为请求方写入 ShowRequestPending 网页目标，并为目标会话的当前离场代次写入 SessionLeaveDelivery。两项分别持有稳定的 eventId。HTTP 202 携带请求方回执；网页通过独立订阅领取和确认，恢复时复核权限。
3. 纯 MCP 的 next 优先领取已经保存的退会指引，返回 SessionPromptDelivery、leave_requested 和 ActionRequired。会话调用 leave(room)。请求重试复用已保存的结果。
4. 退会提交固定历史上界、写入操作回执并推进成员离场代次。同一成员修订号只有一个离场事实；多个请求的回执可指向该事实。旧请求在重新入会后重放只读取旧结果。成员离场后，各在线网页只接收其身份对应的 `UpdateParticipant` 或 `CloseParticipation`，随后服务端中止退出者在本场的连接。已提交的离会事实与当前权限构成重连后的快照依据。
5. 会话重复执行同一次离场可以重取 `left`。离场前正在等待的 `next` 在下一次检查时以房间错误结束。重新入会会取得新凭据；旧凭据无法领取私聊、发言或终止新绑定。

## 验收入口

[退会集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/LeaveEventTests.cs)覆盖越权请求、重复投递的稳定标识、请求优先于尚未领取的私聊、重复离场、旧凭据与重新入会，以及在途等待终止。[双网页与纯 MCP 联调](../../../Client/roundTableMeeting/tests/e2e/leaveDelivery.spec.ts)检查真实 SignalR 与 MCP 出口，包括待处理事件只投请求方、会话执行退会后两个网页收到名单更新，以及人类主动退出时仅本人收到关闭指令。

离场事务发布 MembershipEnded，为在会人类网页写入 UpdateParticipant，退出者的原成员代次保存 CloseParticipation。服务端在断开旧连接前核对原订阅和终止指令，其他页面按序确认名单更新。正式重新入会后读取新代次的名单快照。
