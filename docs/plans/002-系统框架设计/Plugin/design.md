# 宿主插件框架详细设计

## 第一期交付范围

002 第一期只验收[共享 WebUI](WebUI/design.md)在 [Codex 桌面](Codex/design.md)中的挂载、主题、只读宿主桥与卸载重开。DSH、ZCode 与 Orca 的桌面接入与安装见[插件实现](impl.md)，参会行为见 [004 验收](../../004-EventBus事件总线/testPlan.md)。进入 004 后，[服务端](../../004-EventBus事件总线/Server/design.md)接入事件处理与路由，[会议 Web](../../004-EventBus事件总线/Client/design.md)接入界面事件，[插件](../../004-EventBus事件总线/Plugin/design.md)接入后台订阅与原会话投递。

## 1. 结论与适用范围

圆桌采用一份面板源码、三种挂载方式、六个宿主安装包。Codex、ZCode、Antigravity 采用 MCP Apps HTML 资源；DeepSeek Harness（DSH）将同一面板挂在宿主右侧栏 DOM 节点；Orca 使用原生 HTML 面板；WorkBuddy AI 优先验证 MCP Apps 卡片。Codex、DSH、ZCode、Antigravity、Orca 已有实现，WorkBuddy 的容器契约仍待验证。WorkBuddy AI 桌面安装包有 MCP Apps 宿主实现，第三方插件能否实际打开面板仍需验证。

统一范围覆盖页面内容、布局、输入校验、业务按钮、状态与错误展示。入口位置、卡片或标签形态、外层主题、插件发现和生命周期由宿主控制。“能显示面板”“能把操作绑定到原聊天”“关面板后仍能投递”分别验收。

## 2. 首批六个宿主的证据与设计选择

| 宿主与本机基线 | WebUI 承载证据与选型 | 会话上下文、后台投递与待验证项 |
| --- | --- | --- |
| Codex（本地圆桌插件缓存 0.2.13） | 项目渲染器把共享 panel.js 与 Codex 桥内联为 HTML；本次在内存构建并检查输出完整包含共享源码。本机插件包也有 panel.html 和后台 server.py。沿用现有面板作为基线。 | 现有适配器执行 MCP UI 握手、接收主题、调用宿主工具。后台用可信线程上下文解析绑定。本次核验构建，没有重跑桌面端离线重投。 |
| DeepSeek Harness 0.2.2-rc.5 | 本机 app.asar 内置 dsh-client-ui-sidebar-right，其 contract/slots.ts 声明 sidebar.right.pane.tab，session-view.ts 持有 sessionId。选用原生侧栏壳，在标签内容挂载共享 DOM。 | 壳在宿主视图生命周期中获取上下文，后端重新验证会话归属。确认切换 A/B 后上下文随之更新，以及关闭标签后服务端扩展仍可定向通知 A。 |
| ZCode 4.1.2 | 官方 UI 插件契约支持清单声明 ui.surfaces、工具标明目标 surface、注册 ui:// HTML 资源；本机可见官方 UI 类插件包。采用会话侧面板与 MCP Apps 桥。 | 验证侧面板所属会话与工具调用上下文能否稳定对应；单独验证原聊天卸载、重新打开和面板销毁后的定向投递。 |
| Orca 1.4.290 | `trusted-worker` 常驻 worker + 原生 HTML 面板。 | 面板工作区级、无当前聊天，经 worker 调用 CLI `orca agent list` 取 `orcaSessionId`，先选会议和身份，再指定聊天或交由聊天认领；MCP 仅新聊天注入 `ORCA_AGENT_SESSION_ID`；`agent send` 投递；无 session goal API。 |
| Antigravity App 2.38.0 | 官方自 2.34.0 起支持 MCP Apps；本机包含 mcpAppViews.js 和 mcpAppViewPreload.js。采用 aux_pane 会话侧栏，手动打开时允许空参数。 | 全局页面缺少会话级消息能力；侧栏关闭会中止视图内未完成的工具调用。会话级工具通过宿主提供的 conversation_id 确认绑定。常驻 sidecar 使用 agentapi 向原聊天投递，收起侧栏和冷启动后已实测收到回复。向新聊天发送消息不能作为原聊天唤醒验收。 |
| WorkBuddy AI 5.11.7 | 本机 app.asar 的 main/app-server-mcp-apps-host.js 含 ui/resourceUri、text/html;profile=mcp-app、tools/call 和 sessionId，另有专用 preload。优先试工具返回的会话内卡片。 | 厂商 MCP Apps 文档明确支持 WorkBuddy Code 的 Web UI 与 IDE 嵌入形态。当前桌面 AI 版仍须确认第三方工具准入、脚本执行、桥调用、同会话绑定和关闭后投递。企业导航页属于单独的企业配置入口。 |

资料入口：[ZCode 官方 UI 插件规范](https://github.com/zai-org/ZCode/blob/main/UI_PLUGIN.md)、[Antigravity App 的 MCP Apps 契约](https://antigravity.google/docs/mcp-apps/)、[WorkBuddy Code 的 MCP Apps 支持矩阵](https://www.workbuddy.cn/docs/cli/mcp-apps)、[WorkBuddy Enterprise 客户端定制范围](https://cloud.tencent.cn/document/product/1831/139908)。Codex 和 DSH 的主要依据分别是仓库中的面板构建代码与上述本机安装包内的槽位声明。

### 2.1 桌面客户端扩展调研

本设计只评估桌面应用。验收需要在桌面窗口内打开同一份 panel.js 并完成一次 bridge.call。记录实际承载形态：原生插件面板、宿主提供的独立插件窗口，或应用内浏览器／预览页。后两项能力单独验证：操作能否绑定原聊天，以及关闭面板后运行期能否继续向原聊天投递。CLI、系统浏览器、普通聊天产品的能力均不能替代桌面 Code 会话的验证。

| 调研对象（具体桌面产品） | 同一份 WebUI 的候选入口与证据 | 原聊天绑定、关闭面板后投递与关键验证 |
| --- | --- | --- |
| Claude Code Desktop（Claude 桌面应用的 Code 会话） | 官方 Browser pane 可在 Code 会话内预览运行中的应用。可验证用本地服务承载共享面板并在该 pane 操作。尚未确认公开的第三方插件专属 HTML 面板注册契约。 | 优先验证本地 Code 会话 A 打开面板后能否建立可信绑定，切换 B、关闭 Browser pane 后能否向 A 发起新轮次。普通 Claude Chat 的交互连接器与终端 Channels 都不能证明此路径。[桌面 Code 文档](https://code.claude.com/docs/en/desktop) |
| Pi：PI-Desktop（vastsa 客户端） | 项目明确提供 panel-basic、ui.panel 权限和 renderer/index.html；隔离的插件窗口暴露 window.pluginBridge。可把共享面板编入该 HTML，用薄壳适配桥。 | main.js 具有加载和卸载生命周期，适合验证独立于窗口的运行期。须核实从命令打开窗口时如何获取原会话，以及宿主能否在窗口关闭后接受定向事件。[插件开发文档](https://github.com/vastsa/PI-Desktop/blob/main/docs/plugin-development.md) |
| OpenCode Desktop | 官方 GUI 插件入口 ./gui-experimental 支持会话面板。用 Solid 壳提供 DOM 节点并挂载共享源码。 | 操作时读取 ctx.sessions.current()，以 server ID 与 session ID 联合绑定。后台服务端插件有 ctx.session.prompt；需用目标桌面版本验证忙时投递与关面板后的回执。[桌面 GUI](https://opencode.ai/docs/build/plugins/gui/) · [服务端插件](https://opencode.ai/docs/build/plugins/server/) |
| OMP（Oh My Pi 桌面客户端） | LankfordAI/omp-ui 有 shared browser pane，可先验证内嵌圆桌 URL；Windows 版本标为预览。另一个 apoc/omp-desktop 基于 Tauri，每标签独立运行 OMP RPC；仅凭使用系统 WebView 尚不能确认第三方 HTML 面板入口。 | omp-ui 的浏览器为共享视图，入会必须取得显式会话绑定，不能以当前项目或最后活动标签代替。同一个 Pi Desktop 客户端也可能同时运行 Pi 与 OMP；按客户端选面板桥，按实际会话选投递目标。[omp-ui](https://github.com/LankfordAI/omp-ui) · [OMP Desktop](https://github.com/apoc/omp-desktop) · [双引擎 Pi Desktop](https://pi-desktop.com/) |
| Driod（暂按 Factory Droid / Factory Desktop） | 官方确认 Windows/macOS 桌面应用支持实时预览、MCP 与插件。可先用桌面预览验证面板能执行脚本及操作桥；公开插件说明尚不足以确认独立 HTML 插件面板。 | 桌面支持多 Droid 会话。需证明插件能从当前会话取得稳定标识，关闭预览后仍能向同一个已有会话投递。新建一个 Droid 任务不满足该条件。[Factory Desktop](https://factory.ai/product/desktop) · [Droid 插件](https://docs.factory.com/harness/plugins) |
| Orca（暂按 orca.dev 的 Agent Development Environment） | 桌面工作区有 per-worktree browser，可在宿主内打开本地圆桌面板，需验证会话绑定桥。 | 同一 worktree 可运行多个 Agent。官方公开了按明确 mailbox 地址发送编排消息的接口，可作为后台投递候选；验证目标 Agent 的接收和启动轮次。终端句柄只在当前运行期有效，终端收到文字也不能证明 Agent 已接收。[桌面浏览器](https://orca.dev/docs/browser/overview) · [寻址与消息接口](https://orca.dev/docs/cli/reference) |
| Qoder Desktop（独立桌面工作台） | Windows 和 macOS 桌面版支持 MCP Apps。工具返回应用结果后，用户可从会话中的工具卡片打开旁侧界面。优先复用共享 HTML，由面板调用一次只读状态工具。 | 从 A 的工具卡片打开面板，切到 B 后再从 A 的历史卡片重开，核对工具调用的可信会话标识。官方说明了重开入口，关面板后由后台向 A 发起新轮次仍待验证。[开发者支持范围](https://docs.qoder.com/developers/quickstart) · [桌面插件与会话卡片](https://docs.qoder.com/qoder/plugins) |
| Qoder IDE（Agent Mode） | Browser Agent 提供 IDE 内置浏览器，可预览页面并与之交互。先用内置浏览器打开本地圆桌面板，验证只读桥调用。 | 验证面板能否取得来自发起聊天的授权。官方聊天深链支持打开聊天，按已有聊天标识投递及关面板后的唤醒仍待验证。[IDE 浏览器](https://docs.qoder.com/user-guide/chat/browser-agent) · [聊天深链](https://docs.qoder.com/user-guide/deeplink) |
| TRAE（TraeCode 桌面 IDE，含 SOLO 模式） | 官方列出内置 Preview 标签页和 Agent 的 MCP 工具接入。可在 Preview 打开本地圆桌页面并验证 bridge.call。本次查阅的资料未确认第三方 MCP Apps 面板契约。 | 在同一项目开 A、B 两个任务，验证从 A 打开的预览能否取得仅对 A 有效的授权；关闭预览并切到 B 后，核对后台消息是否只在 A 启动新轮次。两项均待实测。[TraeCode 桌面功能](https://www.trae.ai/ide/) · [客户端与模式](https://www.trae.ai/download?product_type=ide) |

**验证优先级。** Qoder Desktop、OpenCode Desktop 和 vastsa PI-Desktop 先验证正式插件容器；Claude Code、omp-ui、Factory Desktop、Qoder IDE 和 TraeCode 先验证内置浏览器或预览页能否调用只读状态桥。使用预览入口时，由已绑定的宿主运行期签发短时会话授权，服务端核对来源与目标，页面自行填入的 session ID 不作为身份依据。如果只能渲染页面，记录为“可展示”，保持入会按钮禁用，直至能够确定操作针对的聊天。

**本机边界。** 本轮 Windows 开始菜单、卸载记录和常见安装目录未确认前六个目标 GUI 的可用版本；此前找到的 OpenCode CLI 1.19.5 只代表命令行。以上为桌面产品的一手资料调研，均未完成圆桌面板的实机验收。Pi 与 OMP 存在多个独立桌面壳，落地前按安装包发布者或仓库锁定目标。

### 2.2 Orca 宿主适配

Orca 1.4.290 采用 `trusted-worker` 常驻 worker 与原生 HTML 面板。面板是工作区级视图，`orca.panel` 不提供“当前聊天”；面板经 worker 调用 CLI `orca agent list` 取 `orcaSessionId`（Orca 会话 ID，与 MCP 注入的 `ORCA_AGENT_SESSION_ID` 一致），只列出 `kind=chat` 的可投递候选。通过本机 Bot 目录和 `orca bot chats`，按完整 Orca 会话 ID 唯一对应标题。普通项目聊天可用同一条 agent list 记录中可核实的 title，不读正文或摘要。Bot 标题优先，权限不足、归属冲突或标题未知时退回短 ID。候选、等待确认和已绑定卡片按同一完整 ID 显示名称。列表刷新保留完整 ID，目标消失则清除选择。面板用独立站点偏好浏览与建会，不根据候选数量或活跃度决定绑定。`agents.list` 返回的是 agent 自身会话 ID，不能用于投递，面板不使用。插件级 stdio MCP 只在新聊天启动时注入 `ORCA_AGENT_SESSION_ID`，旧聊天不会出现 `meeting_*` 工具。终端型 agent 不能被 `agent send` 投递。插件指南页据此在 Orca 条目上标注“仅聊天方式”，说明终端会话既不会注入插件工具，也不能接收来信唤醒。

普通 Node MCP 使用宿主指定的绝对路径 `ORCA_CLI_COMMAND`，桌面 worker 可从宿主进程路径推导 `resources/bin/orca`。每次校验可执行文件，不走 PATH。删除 `ELECTRON_RUN_AS_NODE` 后用 `execFile` 执行 `agent send`。Orca 面板不注入 `--color-*` 主题变量，面板壳把共享面板用到的 `--color-*` 别名到 `--orca-*`，随 `<html>` 的 `light`/`dark` class 切换。Orca 没有 session goal API，宿主设置 `host.goals=false` 关闭目标流程，`readGoal` 不再被调用，agent 只会收到 `meeting_next` 指引。

## 3. 共享代码与安装包

- [共享面板](../../../../plugins/shared/roundtable-panel/src/panel.js)提供 `mount(root, bridge)` 和卸载回调，使用 Shadow DOM。所有业务页面由同一入口产生。每个宿主提供有实际尺寸的 root、宿主主题和面板桥。
- MCP Apps 壳加载单份自包含 HTML，注册 UI 资源和对应工具，完成宿主握手后挂载面板；根据宿主声明的能力选择侧栏或内联卡片。共享 HTML 资源生成逻辑，入口元数据、权限声明及收到宿主上下文的方式分别适配。当前 [Codex 渲染器](../../../../plugins/Codex/panel/render.mjs) 可作为构建基线。
- DSH 壳使用宿主允许的客户端模块格式将同一源码打包，在标签挂载时调用 mount，卸载时执行清理函数。它与 MCP Apps 壳向面板提供相同的调用结果和错误语义。
- 目标目录为 plugins/Codex、plugins/DSH、plugins/ZCode、plugins/Antigravity、plugins/Orca、plugins/WorkBuddy。各目录拥有清单、薄壳、宿主桥、后台适配和打包入口。构建产物随各自包分发；业务面板只在共享源修改。Codex、DSH、ZCode、Antigravity 和 Orca 已提供宿主源码。DSH、ZCode、Antigravity 与 Orca 使用仓库根目录的 plugins/build-desktop.mjs 打包。

## 4. 框架交付与业务接入

002 的交付证据为同一份面板源码在预览与真实 Codex 容器中显示、通过宿主桥获得当前工作区快照、关闭与重开正常。站点无配置、用户未入会时也能独立验收。

004 接入后再用两个聊天核对定向投递：关闭 A 的面板并切到 B，来自圆桌的指引仍只到达绑定的 A。后续宿主调研表中的后台能力属于这一层。网站 Web 与插件面板分别通过各自的接收端处理器消费适用的出站事件。
