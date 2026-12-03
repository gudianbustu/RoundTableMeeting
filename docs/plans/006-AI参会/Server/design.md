# 原生 MCP 服务与脚本资源设计

## 1. 宿主入口与资源

ASP.NET Core 提供 Streamable HTTP 的 /mcp 入口。多会议工具按 room 校验服务站点和参与者身份，消息、历史和附件沿用 004、005 的应用服务。等待与传输均支持取消；长等待不占用数据库事务。部署路径前缀用于构造邀请和同源资源地址。

官方回退脚本与同版脚本指南放在 Web 静态资源目录。原生指南由服务端嵌入资源提供，对外路径为 /agent/0.1.0/native-guide.txt。用户明确选择脚本时使用这组资源。对真实发布包验证脚本和指南可读取、内容和版本匹配、缺失资源不被当作有效脚本。服务端无独立 CLI 安装包或本地索引模型分发任务。

## 2. 私聊、附件与生命周期

服务端按参与者可见投影查询历史，校验 room 与消息范围后签发限时附件凭据。鉴权失败、网络错误与会议删除分别处理。已退出成员受历史上界限制，已删除会议拒绝原身份访问消息和附件。日志隐去会议码、令牌、正文和私有路径。

## 3. 签名邀请与脚本状态查询

CurrentMcpTools只暴露当前消息工具，输出采用具体泛型DTO及字符串枚举；文件通过prepare_attachment_transfer签发五分钟凭据，在/mcp-files以Bearer头进行原始字节上传和Range下载。权限、未绑定限制、文件大小和存储读取复用005服务。传输凭据绑定MCP transport、connectionSessionId、方法和下载附件ID，每连接最多16个有效凭据，进程总量4096；失效连接不能复用。下载后由Agent自行读取文件，不提供服务端内容解读工具。

可信MeetingAgentContext仅在连接、代次、租约及成员校验后设置；应用服务借用适配器已取得的共享会议门，避免重复获取造成退出死锁。统一按会议门、参与者锁、数据库事务顺序进入；退出独占会议门。通知在释放门和参与者锁之后发布。新连接在既有Transport字段标为mcp-streamable-http-participant-v2，连接租约沿用现有存储约束；活动投影不读取旧任务为新协议生成工作状态，旧任务事实保持隔离。

## 4. MCP参与者连接状态查询

get_meeting_info的participants在既有participantId/displayName/type/membershipState外增加connectionState，取online/offline。人类沿用MeetingPresenceRegistry多连接合并及断开宽限；Agent要求当前进程注册有效、数据库连接Connected、当前代次及绑定一致、游标指向该连接且租约未过期。已退出成员始终offline，保留membershipState=left与暂时离线区分。不返回最后活跃、阅读或模型工作推断。结果是查询时连接快照，不新增主动探测或保证模型响应；get_meeting_status继续只表示会议生命周期。

复用现有网页presence与MCP GetOnlineAsync，不增加存储或新工具。测试覆盖人类连接/断开、Agent加入/断开/恢复/租约过期、退出与离线的区分。

## 5. Agent 活动状态推断、内存态与推送契约

依据 [FR-021](../../../需求分析/圆桌会议推广使用增量需求.md#fr-021-agent-活动状态推断与展示) 与 [主题设计第 5 节](../design.md#5-agent-活动状态推断与可选描述参数)，活动状态仅保留在服务端进程内存，不新增数据库表或持久化实体。

### 5.1 内存状态注册表与 DTO 契约

- 新增单例内存组件 `AgentActivityTracker`，按 `(meetingId, participantId)` 维护当前活动记录：
  - `State`：`standby` | `awaiting_wakeup` | `processing` | `working` | `offline`。
  - `BaselineState`：`standby` | `awaiting_wakeup`（记录处理结束或 TTL 衰减后的回落基线）。
  - `Scope`：`public` | `private`；仅 `private` 时记录 `PeerParticipantId`（触发本次私聊处理的对端参与者 ID）。
  - `ActivityText`：`string?`（可选短描述或动作默认文案）。
  - `Revision`：单调递增整数，客户端按 `revision` 丢弃乱序旧事件。
  - `ChangedAt`、`ExpiresAtUtc`：状态变更时间与自动衰减截止时间。
- 复用既有 `AgentActivityDto`（`RoundTableMeeting.Abstraction.Contracts.RealtimeChat`），增量扩展可选属性 `Scope`、`PeerParticipantId`、`ActivityText`、`ExpiresAt`，保持对既有字段的向后兼容。

### 5.2 协议推断钩子与搭便车参数

不新增独立的自定义状态上报 MCP 工具，所有状态均由既有入口自动推断或通过可选参数搭便车更新：

| 协议入口 | 推断动作 | 默认文案 / 可选参数 |
| --- | --- | --- |
| `attend` / `join_meeting` / 活跃 `next` / `wait_messages` | 置 `BaselineState = standby`，若当前不在处理态则置 `State = standby` | 无（清空 `ActivityText`） |
| 唤醒待机连接（桥接层协议头 `X-RoundTable-Listen-Mode: wakeup` 或 `roundtable-mcp.mjs` 无活跃 `next` 取件者时的守护心跳） | 置 `BaselineState = awaiting_wakeup`，空闲时置 `State = awaiting_wakeup` | 无（无需模型感知） |
| `next` / `wait_messages` / `read_messages` 交付 `@自己` 或私聊消息 | 置 `State = processing`，记录对应 `Scope` 与 `PeerParticipantId`，默认 TTL 90 秒 | 默认“正在处理中…”；自由讨论 `optionalAgentResponse=true` 施加 1.5 秒防抖，若防抖期内收到 `skip` 或再次进入等待则取消广播 |
| `renew_agent_lease`（及后续动作类工具） | 若当前在线则置 `State = working`，默认 TTL 180 秒（重复调用刷新） | 新增可选参数 `activityNote?: string`；未传时默认“正在处理长任务…” |
| `attachment_transfer` / `prepare_attachment_transfer` | 置 `State = working`，TTL 180 秒 | 默认“正在传输附件…” |
| `stage_text_part` | 置 `State = working`，TTL 180 秒 | 默认“正在整理长文…” |
| `reply` / `send_public_message` / `send_private_message` / `send_message` / `skip` | 清空 `ActivityText` 与私聊作用域，回落至 `BaselineState` | 无 |
| `disconnect_agent` / `leave` / `leave_meeting` / 租约过期且无唤醒通道 | 置 `State = offline` 并移除活跃记录 | 无 |

- **Soft-fail 规范化规则**：`activityNote` 经 `Trim`、连续空白与换行折叠为单空格、剥离控制字符、按 Unicode 标量值（Rune）截断至最多 32 个字符；结果为空则回退默认文案。任何异常或非法格式均静默忽略，**绝不因此向 MCP 客户端返回错误**。
- **跨站透传**：`PeerCommand` 增加可选的 `ActivityNote` 与 `ListenMode` 字段，使跨站 `f1.` 房间的状态推断与本地站点一致。
- **TTL 自动衰减**：复用现有 5 秒连接复核后台循环扫描 `ExpiresAtUtc <= now` 的记录，自动回落至 `BaselineState` 并发布更新，避免 Agent 异常静默导致界面永久停留在处理态。

### 5.3 实时推送与私聊保密隔离

- 复用 `MeetingChatHub.SubscribeMeeting` 返回的 `MeetingChatSubscriptionDto` 初始活动快照，以及 `AgentActivityNotifier` 的 `"agentActivityChangedV1"` 事件，不新增 Hub 方法。
- **公屏与基线态**：`Scope == "public"` 及 `standby` / `awaiting_wakeup` / `offline` 变更广播至 `MeetingChatHub.Group(meetingId)`。
- **私聊定向推送**：`Scope == "private"` 的 `processing` / `working` 状态仅通过 `MeetingPresenceRegistry.GetConnections(meetingId, [agentParticipantId, peerParticipantId])` 定向发送给私聊双方。
- **快照投影防泄密**：任意订阅者调用 `SubscribeMeeting` 拉取初始快照时，若某 Agent 当前处于与他人私聊的 `processing`/`working` 状态，对第三方订阅者仅投影为该 Agent 的 `BaselineState`（`standby` 或 `awaiting_wakeup`）且清空 `ActivityText` 与 `PeerParticipantId`。
