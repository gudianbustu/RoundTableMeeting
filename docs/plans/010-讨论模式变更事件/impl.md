# 讨论模式实现

MeetingWorkspaceService 在创建者的切换事务中保存 MeetingDiscussionChange、系统消息及 UpdateDiscussionMode。切回点名时按本次生效序号关闭先前的 OptionalResponse；点名与私聊待办继续有效。

Web 从持久化的模式变更读取生效序号，刷新当前会议。MCP 只领取仍有效的待办，服务端在提交可选回复时再次核对话题边界。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SimpleMeetingTests.cs)
