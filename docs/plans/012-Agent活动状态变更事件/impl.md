# Agent 活动状态实现

AgentActivityTracker 根据协议操作维护公开和私聊活动及其修订。AgentActivityNotifier 交给 MemberStateEvents，SceneActivities 按房间、场景代次和可见成员过滤后推送 agentActivity。

行动待办的待领取、处理中和完成状态取自 SessionInboxEntries。重连后按当前身份读取快照。私聊引起的活动只发给获准成员，其他人只能取得公开投影。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
