# 退会事件实现

## 从网页请求到会话离场

1. 工作台向本场成员的 `control/leave` 提交请求。服务端校验创建者或邀请人权限与目标资格，重复请求复用待处理标识。
2. AgentLeaveRequestedPublisher 在同一事务中写入目标专属的 SessionLeaveDelivery。请求方收到 HTTP 202，目标会话的 next 优先领取退会指引。
3. 实际退出时结束成员资格，SceneLifecycle 登记 memberLeft。提交后通知场景并刷新在会网页名单。已退出的旧凭据无法领取待办，也不能终止重新入会后的绑定。

[退会集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/LeaveEventTests.cs)核对请求权限、重复操作、退会优先级与旧凭据失效。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
