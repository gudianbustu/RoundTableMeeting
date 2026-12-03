# 参与者列表实现计划

按[组件设计](design.md)更新现有features/meetingWorkspace/components/ParticipantList.tsx及其模块调用方；复用既有Ant Design组件、受控输入和错误适配。

1. 先更新视图类型与props，再修改渲染及操作回调，不让组件直接访问Kiota生成Client。
2. 实现设计中的权限、加载/失败/取消与成功状态；切会时旧回调不得影响新会议。
3. 覆盖实际用户操作、拒绝边界和键盘可访问性，接入[主题测试计划](../../../testPlan.md)；不把静态字符串断言当作完整验收。

在线/离线分组、离线默认折叠、提及和私聊入口已实现并验证；Agent可靠在线来源待第3批。

## Agent 活动态常驻展示实施

依据[组件设计](design.md)与 [FR-021](../../../../../需求分析/圆桌会议推广使用增量需求.md#fr-021-agent-活动状态推断与展示) 细化如下：

1. **类型与契约同步**：更新 `features/meetingWorkspace/types/realtimeChat.ts` 中的 `AgentActivityState`（扩展 `standby`、`awaiting_wakeup`、`processing`、`working`、`offline` 并保留旧枚举回退）及 `AgentActivity` 字段（`scope`、`peerParticipantId`、`activityText`、`expiresAt`）。
2. **列表副标题升级**：在 `ParticipantList.tsx` 中消费既有 `agentActivities` prop，将在线 Agent 名称下方的静态 `AI Agent` 文案替换为常驻状态点与状态文案：
   - `standby`：实心绿点 + `正在待命`
   - `awaiting_wakeup`：半实心/空心蓝琥珀点 + `等待唤醒`
   - `processing`：呼吸动效点 + `正在处理…`
   - `working`：呼吸动效点 + `activityText`（缺省时显示 `正在处理长任务…`）
   - 未收到活动快照但 `presence === 'online'` 时默认回退展示 `正在待命`；超长短描述单行省略并通过 `Tooltip` 展示全文。
3. **布局与边界校验**：桌面、紧凑模式与窄屏保持不换行撑破；离线成员仍归入折叠分组；补齐 `ParticipantList.test.tsx` 覆盖五态渲染、超长描述省略提示与未泄露第三方私聊活动态。
