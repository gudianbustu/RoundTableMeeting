# 成员移除实现

MeetingMembershipService 核对创建者和目标，事务内结束资格并更新代次、保存回执。SceneLifecycle 将 memberLeft 与业务变更一同登记。提交后场景处理离场，其他在会网页重新读取授权名单。原绑定后续请求按当前成员资格校验。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
