# 成员显示名称实现

MeetingNicknameService 统一处理人类与 MCP 改名请求。服务端在事务中校验在会资格和名称唯一性，实际改名且提交成功后才调用 SceneRosterNotifications。网页重新读取名单，历史作者和提及保留写入快照，待办仍按成员 ID 关联。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
