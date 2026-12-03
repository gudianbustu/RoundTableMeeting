# 消息和退会事件的服务端实现

## 新增一种输出

服务端在已核验业务事实和接收资格的入口调用 `IEventBus.Project<TEvent, TOutput>(fact, participantId)`。总线在当前 DI 作用域内解析 `IEventHandler<TEvent, TOutput>`。每个事实与输出类型的组合对应一个注册，相同事实可以产生多个逐身份投递。例如，LeaveRequested 面向请求方生成 ParticipationDelivery，面向目标会话生成 LeaveInstruction。扩展事件时新增事实、处理器和调用点，再补对应出口的测试。

对于两类消息，ProjectWebMessage 和 ProjectSessionMessage 是 [消息专用的扩展方法](../../../../Server/RoundTableMeeting.Abstraction/Contracts/EventBus/MessageEventBusExtensions.cs)。它们将现有可见消息映射到类型化输入，再调用同一个泛型入口。成员退会直接使用类型化事实。

## 一条发言的两种输出

[公屏](../../005-公屏发言事件/impl.md)与[私聊](../../006-私聊事件/impl.md)沿用既有认证发送接口。消息、去重依据和逐身份可见顺序由原写入事务保存。分发器处理已保存的发言时重新核对会议和成员状态，从仓储取得该身份的可见消息，再交给 [MeetingEventBus](../../../../Server/RoundTableMeeting.Application/EventBus/MeetingEventBus.cs) 投影。每个会议以 meetingId 隔离；DI 作用域按调用建立。

| 实际出口 | 输入与投影 | 接收处理 |
| --- | --- | --- |
| SignalR 的 meetingEvent | 消费者为在线且仍有资格的身份调用 ProjectWebMessage。类型由公屏与私聊范围决定，payload 是当前身份可见的消息。 | Web 校验 meetingId、类型、可见范围和序号，按 messageId 合并。重新订阅后按已授权快照和水位补历史。 |
| MCP 的 next | Poll 从本身份可见流选择待处理消息，按讨论模式、分组和撤销状态筛选，再调用 ProjectSessionMessage。 | 顶层 eventId、type、purpose、guide 标明如何处理；用户正文保存在 message。使用 messageId 回复或跳过。 |
| 成员退会 | 管理请求与已生效的退出各自采用稳定的来源标识。 | 目标会话先取得退会指引；正式退出后，接收者按自身身份更新成员或结束参与。 |

## 重试和恢复

同一会议、持久化来源标识、目标身份、出站类型决定一个稳定的 eventId。对于发言，来源是已保存的 messageId。网页上屏与会话处理同一发言时拥有独立标识；重领同一会话待办保持原标识。用于显示和续读的 visibleSequence 取自目标身份自己的投影。确认 reply 或 skip 沿用现有待办和操作回执。

## 与 004 总体设计的对应关系

这一批实现共用的消息投影和授权处理器。发送、访问资格、SignalR 订阅、next 等待和业务确认仍由各自的现有入口承载。Web 用当前授权快照恢复；按网页订阅代次持久化确认、逐派生项保存送达状态，以及插件通道切换后的补投属于后续工作。业务侧重试沿用已保存的消息和操作记录。
