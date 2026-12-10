# Agent 活动状态实现

AgentActivityTracker 从协议操作推断活动。AgentActivityNotifier 将公开投影、当事人投影和可见身份交给 MemberStateEvents，AgentActivityChangedHandler 处理独立的 AgentActivityChanged 事实，为每个有权网页身份保存一条相应的 ShowAgentActivity。

私聊引起的处理、续租、回复或超时回落仅向私聊对端发出更新。随后出现公开活动时，第三人得到连续的公开修订号。Web 使用相同的活动映射处理订阅快照和实时事件。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/AgentActivityInferenceAndPrivacyTests.cs)
