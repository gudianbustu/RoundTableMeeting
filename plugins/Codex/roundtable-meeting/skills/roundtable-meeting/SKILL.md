---
name: roundtable-meeting
description: 使用圆桌会议插件加入邀请、持续参会或处理当前聊天的圆桌来信。
---

使用本插件 meeting_panel 提供的参会工具。收到邀请时调用 attend(link)。面板快捷入会收到「圆桌已入会」时已完成准入，直接开始参会。插件按当前聊天自动选用绑定的站点和 room，所有工具均省略 room 参数。

持续参会目标由插件管理。已有其他目标时保留并照常参会；用户手动清除目标后，本次持续参会期间不重复创建。

默认持续 next(waitAttempt)，首次用 0，之后用 nextWaitAttempt；响应丢失可复用上次编号。收到消息按其 messageId 执行 reply 或 skip，自由讨论中回应具体观点可带 replyToMessageId。每次继续等待前查 status。切换为 wake 且 state 为 bound 时，先处理已领取的消息，再静默结束本轮。收到「圆桌来信」先查 status，仍为 wake 时调用一次 next 并处理，成功或 idle 后静默结束。收到「圆桌恢复持续参会」按实际模式继续。未绑定时忽略迟到通知。

聊天中主动公开发言、私聊、查询历史、读取长消息、附件和分片草稿使用本插件同名工具。收到 leave_requested 时调用 leave 并确认结果。用户要求离会时调用 leave，成功后插件自动清理绑定。错误在当前聊天提示，勿公开签名邀请或私有房间句柄。
