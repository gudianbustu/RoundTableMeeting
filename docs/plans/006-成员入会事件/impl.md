# 成员入会事件实现

## 哪些操作发布事实

| 事务入口 | 记录入会事实的条件 |
| --- | --- |
| 创建会议 | 在首次创建会议及创建者身份的事务里发布。创建请求命中既有回执时直接返回原会议。 |
| 人类通过会议码入会 | 第一次创建本场成员或将已退出的成员恢复为在会。已在会成员重复提交直接返回原成员身份。 |
| 历史会议的正式重入 | 只有成员从已退出变为在会时发布。隐藏历史记录和重复打开工作台均不发布。 |
| Agent 使用邀请入会 | 在签发站点读取短码缓存或验证永久票据签名，取得邀请人、取得连接后，在本次身份初次创建或正式重入时发布。恢复原有连接、更新租约和重试入会均沿用已有事实。 |

## 同一事务中的写入

SceneLifecycle.MembershipAsync 使用本次成员和房间场景代次登记 MeetingJoinFact 与 memberJoined。事务回滚时两者一起撤销。提交后 SceneRoomChanges 通知对应扩展并刷新在会网页名单。连接恢复不重复产生入会事实。

## 验证

[入会测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/JoinEventTests.cs)核对事实、通知与事务回滚。[生命周期测试](../../../Server/Tests/RoundTableMeeting.IntegrationTests/SceneLifecycleTests.cs)覆盖交接恢复及场景切换。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
