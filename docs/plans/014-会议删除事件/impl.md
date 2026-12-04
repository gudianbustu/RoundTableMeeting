# 会议删除实现

开始删除及清理完成的事务分别发布 MeetingAvailabilityChanged。MeetingAvailabilityPublisher 为受影响账号登记 SetMeetingAvailability，载荷区分 deleting 和 deleted。终止通知单独保存，可在成员及消息数据清理后读取。删除事务清理其余账号投递，包括没有消息外键的会议资料更新。

账号分发器按页面订阅投递。网页关闭原会议视图并重新读取列表，服务端在进入删除中即关闭读写。未收到通知的旧 room 或链接仍受服务端授权约束。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingMembershipLifecycleTests.cs)
