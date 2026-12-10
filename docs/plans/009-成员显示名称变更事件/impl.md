# 成员显示名称实现

MeetingNicknameService 统一处理人类请求与 MCP 改名。实际名称变化时发布 ParticipantRenamed；其处理器按当时在会的网页身份和成员代次登记 UpdateParticipant。

网页重新读取授权名单，后续展示使用新名称。既有消息里的作者与提及保留各自的写入快照，身份和会话待办仍按成员 ID 关联。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingNicknameTests.cs)
