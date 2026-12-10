# 成员在线状态实现

HumanAccountPresence 聚合账号在各页面的连接，最后一条断开后等待配置的宽限期。Agent 的连接状态来自参会协议和租约。MemberStateEvents 在活动会议内取得名单，ParticipantPresenceChanged 由 ParticipantPresenceHandler 处理，为网页登记带在线状态的 UpdateParticipant。

注册页面先读取在线快照，之后按网页订阅接收更新。重连跳过状态快照已经覆盖的历史变化，其他未确认业务事件仍按原游标处理。状态变化只面向有权查看名单的网页。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/HumanAccountPresenceTests.cs)
