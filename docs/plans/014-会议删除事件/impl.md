# 会议删除实现

开始删除的事务发布 MeetingAvailabilityChanged。后台在附件清理成功后，于同一数据库事务内物理删除本场业务记录、创建与删除回执、生命周期凭证哈希和账号通知。失败时保留删除中状态并重试。

提交成功后，EventBus 发布 MeetingRemoved，仅通知受影响账号的当前在线页面刷新。网页断线重连时重新读取目录。完成后再次查询生命周期或删除操作返回 404；旧的创建请求标识可用于一次新的创建。

服务端数据迁移 PurgeDeletedMeetingRecords 清除已删除会议的旧记录，保留现存及删除中的会议。插件收到绑定失效结果后清除对应绑定、面板快照和已绑定的入会请求。

[总体设计](design.md) · [集成测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/MeetingMembershipLifecycleTests.cs)
