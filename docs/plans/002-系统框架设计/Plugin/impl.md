# 插件框架实现

## 构建与装载

从仓库根目录运行 `node Client/roundtable-panel/build.mjs`。渲染器把共享 [panel.js](../../../../Client/roundtable-panel/src/panel.js) 与 [Codex 桥](../../../../Client/roundtable-panel/codex/adapter.js) 内联到插件包的 panel.html。该资源随包分发，修改任一输入都要重新构建。市场清单引用 [Codex 包](../../../../plugins/Codex/roundtable-meeting/.codex-plugin/plugin.json)，Codex 按包内 .mcp.json 使用 Node 启动同目录的 [stdio 服务](../../../../plugins/Codex/roundtable-meeting/server.mjs)。

## 面板调用

1. panel 工具声明 thread 入口与 HTML 资源 URI。宿主通过 resources/read 加载页面，页面完成 ui/initialize 握手，应用主题并挂载共享视图。
2. 首次挂载和点击“刷新状态”都会调用 state。Codex 桥发送 workspace 的 overview 请求，服务只读取宿主随请求附带的 _meta.threadId。缺少上下文时返回可见错误，面板允许重新读取。
3. 返回的 _meta.workspace 包含 readOnly、thread 和 ISO 格式的 readAt。共享视图显示聊天标识与本地时间。每次刷新都重新请求，页面关闭后卸载视图。开发预览另有业务演示数据。事件订阅和投递归入 004。

## 桌面验收

使用仓库市场装载 0.3.0 插件，在无会议的聊天 A 打开面板，确认聊天标识可见。隔一秒刷新，读取时间应变化。在聊天 B 打开面板应看到 B 的标识；关闭并重新打开 A 应再次读取 A。测试机器须能从 Codex 启动 Node。已安装的参会插件与当前仓库框架包版本不同，桌面验收应核对实际装载的版本。

Codex 真机加载与聊天上下文注入可在独立环境就绪后补验。推进 004 时按宿主桥可用设计；桌面验收通过前，验证结果标明使用的宿主环境。
