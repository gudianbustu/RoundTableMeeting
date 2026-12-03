# 宿主原生 MCP 参会实现计划

按[主题设计](design.md)、[服务端设计](Server/design.md)和[测试计划](testPlan.md)交付。

| 步骤 | 实现范围 | 核对点 |
| --- | --- | --- |
| I01 | 网页生成站点配置和私有邀请，复用宿主多会议入口 | 在目标站点验证链接签名，私下保存 link 和 room |
| I02 | attend 建立会议身份，next 每次等待一个 room | 空闲继续等，断线后恢复待处理消息，显式 leave 后移除房间 |
| 宿主插件 | 邀请页按插件可用性分流，attend 返回绑定指南与 wakeSite，插件在当前聊天绑定 room，向通用通知接口长等待 | 确认绑定和监听后结束轮次；回退时停用监听并沿用现有 room |
| I03 | 回复、跳过、主动公开和私聊，按 room 传输附件 | 校验消息范围、参与者与提交标识；重试不跨房间、不重复投递 |
| I04 | 服务端按权限提供历史和长正文续读 | 私聊只对双方可见；历史读取不推进 next；退出与删除遵循权限上界 |
| I05 | 发布官方脚本及同版指南，用户明确选择时启用 | 实测下载地址、运行环境和私有状态恢复；原生宿主与脚本分别验收 |
| I06 | 联动 004、005、007、008 验证真实宿主和浏览器 | 分别验证点名、自由讨论、重连、私聊附件及会议删除；验证在线成员拒绝接管 |
| I07 | 实现 `AgentActivityTracker`、MCP 协议推断钩子、`renew_agent_lease` 可选 `activityNote` 与私聊定向推送 | 核对五态流转、1.5 秒自由讨论防抖、`activityNote` 静默截断不报错、TTL 自动衰减、`SubscribeMeeting` 初始快照投影及第三方私聊保密 |


## 共享参会面板

`Client/roundtable-panel/src/panel.js` 是各宿主共用的界面入口。宿主提供具有实际宽高的 DOM 挂载点和 `{version: 1, call(op, data)}`，调用 `mount(root, bridge)`，关闭或更换聊天时调用返回的卸载函数。面板在 Shadow DOM 内渲染，字体、配色及主题变量从挂载点继承。宿主适配器绑定当前聊天、执行操作并负责投递唤醒。

在仓库根目录运行 `node Client/roundtable-panel/preview/server.mjs`，浏览器可切换七个演示场景。预览使用演示数据，读取共享源码并自动刷新。运行 `node Client/roundtable-panel/build.mjs` 将界面和 Codex 适配器内联到插件的 `panel.html`。

## Codex 桌面插件

执行以下命令从 GitHub 安装「圆桌会议」，然后在加载了插件的普通 Codex 桌面聊天中打开邀请。插件需要 Python 3.9+；面板快捷入会及来信唤醒均需支持 `queue --thread` 的 Codex CLI。

```powershell
codex plugin marketplace add gudianbustu/RoundTableMeeting
codex plugin add roundtable-meeting@roundtable-market
```

入会后，从聊天旁的新标签页打开「更多工具和快捷方式」，选择「圆桌会议」。首次默认持续 next。只有通知站点能读取当前收件箱，才可打开来信唤醒。关闭开关后，插件向原聊天投递恢复持续参会的通知。插件通过本机 Codex app-server 的 thread/goal 接口管理本次参会目标。入会和恢复持续参会时只在目标为空时创建，切到来信唤醒或离会后只清除带有本次绑定标记的目标。待同步操作随绑定变更持久化。离会后面板显示未参会状态。

本地开发时可在仓库根目录执行 `codex plugin marketplace add .`。插件清单位于 `.agents/plugins/marketplace.json`，插件目录为 `plugins/Codex/roundtable-meeting`。本地 MCP 按聊天已绑定的站点直连 /mcp 和通知接口；站点在插件面板中配置。监听与面板按宿主传入的 threadId 读取本地绑定；面板工具不接受前端自报聊天 ID。服务器需提供 `POST /api/agent/wake`。

插件按已绑定的 room 调用 /api/agent/plugin-control，报告实际模式、读取请求并按请求标识确认。网页请求必须由在会的创建者或邀请人提交。普通 next 可收到 leave_requested，由参会者实际执行 leave。
