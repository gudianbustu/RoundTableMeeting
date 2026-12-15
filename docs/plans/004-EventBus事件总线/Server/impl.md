# 入会、消息发布与投递实现

## 事务内确定事实和受众

- 应用层 `MeetingEventBus` 解析发布器和订阅服务。`MeetingStatePublisher` 为可见账号创建资料变更目标。`AgentLeaveRequestedPublisher` 将目标专属指引写入 SessionLeaveDeliveries。
- `SceneLifecycle` 在资格变更时显式记录成员事件，在入会时写入 MeetingJoinFact。房间创建、切换与删除也将接收方和通知内容写入 SceneChanges。
- `MeetingTransactionRepository` 在保存时单次扫描已跟踪的变更，在事务提交后唤醒账号和会话，通知 `SceneRoomChanges` 读取已提交的房间事件。场景切换走自己的核心事务，提交后使用同一交接入口。

## 场景与聊天

`SceneRuntime` 负责授权及场景代次。`SceneContextFactory` 按动作装载数据。`RoomChatActions.cs` 集中处理房间聊天工具和调用分发。只有实现讨论接口的场景开放回复、跳过和讨论模式操作。

`SceneOutboxWorker` 监听 ISceneOutbox.OutboxChanged，并在启动时检查待发项。`SceneInbox` 复核当前场景、房间和 Agent 资格，按 ID 接收后再由工作进程回执。失败保留原事件重试。

## 网页与会话恢复

`SceneRosterNotifications` 按当前房间和场景代次发送 membersChanged。`SceneActivities` 过滤活动受众并提供任务快照。场景页面重载后从当前状态恢复。账号页面使用独立的账号订阅进度。

`SessionEventSubscriptions` 优先返回退会指引。`SessionInboxRepository` 按 SQLite 接收顺序返回当前身份未完成且未撤销的待办，完成时再次检查成员资格及代次。

## 领取与业务完成

`AgentWakeController`、插件事件流和一次核对只探测收件箱，经对端转发时仍保留探测语义。`SimpleMeetingTools.Poll` 先查退会，再处理原生等待编号重试、插件事件引用或收件顺序。`SceneActivities.Claim` 按当前成员和场景条件更新领取标志。插件领取和原生等待在写领取标志前保存重试依据。历史接手使用同一个领取入口。

`SessionInboxRepository.PendingAsync` 在取页前排除默认会议已领取行动，其他场景仍按原确认协议出队。默认会议成功回复、获准跳过后按原事件 ID 结清，聊天发件箱也会重交已关闭结果，供中断恢复。`SceneInbox` 撤回有效行动时同时结束展示。活动事件不进入收件箱。
