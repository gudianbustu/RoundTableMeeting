# 会议信息实现

MeetingWorkspaceService 验证创建者和字段。MeetingStatePublisher 对仍可见本场记录的账号登记 UpdateMeetingInfo，随业务变更提交。账号页面刷新资料，重新打开会议时读取已保存的内容。创建幂等回执和编辑后的资料分开保存。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
