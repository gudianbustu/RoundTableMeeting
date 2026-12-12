# 成员在线状态实现

HumanAccountPresence 聚合账号连接，最后一条断开后按已有宽限期更新。Agent 的在线判断使用本场有效连接、租约与插件通道。查询 Agent 时批量核对注册信息及当前会话，成员接口同时提供管理操作范围。

插件同步和读取模式只查询当前房间中的绑定成员。普通心跳仅更新 PluginSeenAt。模式首次登记、发起切换和匹配的切换确认随业务事务提交后唤醒绑定会话，过期确认不能覆盖待处理请求。

MemberStateEvents 通过 SceneRosterNotifications 通知当前场景有权网页刷新。重连后从 `GET /api/rooms/{room}/scene/members` 读取当前快照。在线状态独立于参与资格和任务处理进度。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
