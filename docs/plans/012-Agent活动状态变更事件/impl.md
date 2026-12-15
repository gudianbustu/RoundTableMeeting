# Agent 活动状态实现

连接基态由 `AgentActivityTracker` 和 `MemberStateEvents` 提供。默认会议的 `SceneActivities` 在有效领取时生成处理状态，`MeetingProgress` 按房间、场景代次、成员、离场代次和活动 ID 区分自动处理、自报工作与传输。只有本人当前绑定可更新或结束所报工作。工作使用现有处理和执行期限，心跳不续期。收件事实持久保存，短期描述仅存在于服务进程。

原生 MCP 的 `CurrentMcpTools.RenewAndTrackAsync` 先续连接。续租成功后，`AgentActivityTracker.EnterWorkingAsync` 仅在清理空白和控制字符后仍有说明时更新工作状态。纯保活不增加活动版本、不触发活动通知，也不延长原展示期限。

自动处理沿用行动 ID，主动工作和传输各有独立的活动 ID 与版本。`MeetingProgress.Start` 区分同一消息的关联任务与独立工作。已领取的默认会议行动只从有效的进程内活动恢复展示。结束展示或展示到期不关闭待办，旧标识不能再更新，仍有效的行动可以重新开始工作。

`SceneTransferTickets` 在实际兑换票据时才投影传输，结束或异常均在 finally 清理。上传票据绑定已验证的活动，下载按附件绑定的原消息匹配。服务端在快照和实时推送前分别核对房间、代次和受众。私聊按双方成员 ID 过滤，房主没有额外权限。

`Client/roundtable-scene-sdk/index.js` 合并快照与刷新期间的增量，按成员和活动分别比较版本，保留已结束标识并处理断连、重连和失效。`sdk/client/room-chat/src/index.tsx` 从可见活动派生成员列表和当前会话的状态条。同一成员优先展示实际传输，再看工作和处理。多人按可见成员合并并允许展开。

[总体设计](design.md) · [事件验收](../004-EventBus事件总线/testPlan.md)
