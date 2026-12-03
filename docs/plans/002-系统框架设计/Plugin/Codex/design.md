# Codex 桌面插件适配详细设计

第一期由 Codex 桌面承载[共享 WebUI](../WebUI/design.md)。宿主包为 `plugins/Codex/roundtable-meeting/`，框架闭环从用户打开面板到宿主返回当前聊天的工作区快照。

## 1. 构建与启动

现有[渲染器](../../../../../Client/roundtable-panel/codex/render.mjs)把共享 panel.js 和 [Codex 面板桥](../../../../../Client/roundtable-panel/codex/adapter.js)内联为一个 HTML 资源。[构建入口](../../../../../Client/roundtable-panel/build.mjs)将其输出到目标插件包的 panel.html。宿主包负责注册面板资源和面板可调用的工具。修改 UI 回到共享源码；修改握手、主题或宿主工具映射只涉及适配层。

1. 用户在目标聊天打开插件面板。壳向父宿主发起 `ui/initialize`，使用返回的上下文设置主题，然后发送 `ui/notifications/initialized`。
2. 壳在有实际尺寸的根节点挂载共享面板。桥将 `state` 映射为 workspace 的 overview 操作；002 只注册只读的 workspace 工具和 panel 入口。现有握手、工具名和映射以适配器源码为基线。
3. 工具响应按请求 ID 匹配，成功时解析工作区视图，错误和超时返回给面板。收到宿主主题变化通知时更新主题。页面卸载时清理本次挂载并忽略迟到响应。

## 2. 框架桥的最小调用

共享面板发出 state，Codex 桥通过 tools/call 调用 workspace 的 overview 操作。工具从调用元数据 _meta.threadId 确定当前聊天，返回该上下文可展示的工作区快照。002 的快照只包含只读标记、宿主给出的聊天标识和本次读取时间，无需账号、站点或参会绑定。面板根据调用结果绘制，不接受前端自报的 threadId 作为身份依据。握手失败、工具拒绝或调用超时均须可见；超时后到达的旧响应不能改变已经关闭的视图。

## 3. Codex 桌面验收与交接

在没有活动会议的 Codex 聊天中打开圆桌面板，观察共享 UI 按宿主尺寸和主题显示，并验证 state → workspace/overview → 快照 → 页面刷新完整往返。关闭后重新打开，首次请求应重新发起；交错打开 A、B 时各自读取自己的快照。单独构建 HTML 或浏览器预览成功只覆盖资源与界面部分。

004 复用这个入口接入后台订阅、原会话定向投递及确认，见 [004 插件运行时设计](../../../004-EventBus事件总线/Plugin/design.md)。关闭面板后仍能收到点名属于这一阶段的验证。
