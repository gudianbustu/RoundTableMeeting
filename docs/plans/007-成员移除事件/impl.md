# 成员移除实现

创建者的移除请求由 MeetingMembershipService 核对创建者和目标身份。事务将目标标为离场，保存成员代次和回执并结束该成员的场景访问，并发布 MembershipEnded。MembershipEndedPublisher 为目标原代次登记 CloseParticipation，为其他在会网页身份登记 UpdateParticipant。

MeetingRealtimeTermination 只向仍绑定原身份的页面出示已登记的关闭事件，随后撤销连接。旧 room 的领取、延迟回复和重试都要核对身份代次；明确重新入会后建立新的投递资格。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/ParticipantRemovalTests.cs)

强制移除派生 ParticipantRemoved，其稳定事实标识与主动退出分别生成。
