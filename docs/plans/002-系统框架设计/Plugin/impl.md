# 插件框架实现

## 构建与装载

从仓库根目录运行 [构建脚本](../../../../Client/roundtable-panel/build.mjs) `node Client/roundtable-panel/build.mjs`。[渲染器](../../../../Client/roundtable-panel/codex/render.mjs) 将共享 [panel.js](../../../../Client/roundtable-panel/src/panel.js) 与 [Codex 桥](../../../../Client/roundtable-panel/codex/adapter.js) 内联到 [panel.html](../../../../plugins/Codex/roundtable-meeting/panel.html)。修改输入后重新构建。市场清单引用 [Codex 包](../../../../plugins/Codex/roundtable-meeting/.codex-plugin/plugin.json)，Codex 按包内 .mcp.json 使用 Node 启动 [stdio 服务](../../../../plugins/Codex/roundtable-meeting/server.mjs)。

## Codex 面板调用

1. `panel` 声明 thread 入口与 HTML 资源 URI。服务从宿主的 `_meta.threadId` 识别聊天，已有绑定时可随工具结果提供 `_meta.roundtablePanel` 展示快照。宿主通过 resources/read 加载页面，页面完成 ui/initialize 握手后挂载。
2. 仅初始化阶段接收父宿主的快照。无快照时由用户点击「读取圆桌状态」。手动读取、刷新或查看入会结果时，桥将 state 映射为一次 `workspace` 的 overview，使用返回的 `_meta.workspace` 绘制。该工具也能执行写入，保留原审批边界。
3. 空闲、切回、重绘、事件和关闭不发起工具调用。拒绝或发送结果未知时由用户核对，取消不重试。后台收件及其他宿主的事件等待见 004。

## 桌面验收

在聊天 A 打开已绑定会议，确认展示初始快照时没有后台审批。在无快照的聊天 B 确认只有手动读取才查询 B。反复切回、拒绝操作、关闭重开，确认不重复读取、投递或写入。测试机器须能从 Codex 启动 Node，全局配置中不应有手动登记的同名 MCP。

若从外部 CLI 安装后已有聊天找不到 `meeting_panel`，按 [Codex 装载流程](Codex/design.md) 重启桌面端并回到原聊天。投递验收使用两个独立聊天，分别核对面板内发送、后台定向唤醒、忙时队列的轮次与标记。

## DSH 与 ZCode 桌面插件交付目标

在本机为 DeepSeek Harness（DSH）和 ZCode 分别交付可安装的圆桌插件。用户在空白聊天选择模型后，在共享面板点击「加入」。DSH 单击完成；ZCode 如弹出宿主代发首条消息的确认框，用户点击一次「发送」后继续。当面板已关闭、用户正在看另一个聊天时，从 Web 点名仍应由原聊天读取消息并在公屏回复。两个宿主分别验收，分别给出可复现的安装、更新和验证步骤。

### 本地安装与更新

在仓库根目录执行 `node plugins/build-desktop.mjs`，产物位于 `.local/desktop-plugins`。桌面包使用同一份面板源码，分别携带宿主适配器。持续参会使用宿主工具，退出后只清理当前聊天所属的圆桌目标。各项桌面实测以 004 验收表为准。

- 运行 `node plugins/package-github.mjs` 生成 GitHub 安装文件。ZCode 从根目录 `marketplace.json` 读取市场，加载 `plugins/ZCode/roundtable-meeting`。DSH 和 Orca 的版本化 npm 压缩包位于 `plugins/packages`。发布新版本时同步更新中英文 README 与邀请安装提示词里的包地址。
- DSH 在桌面端「添加插件」中填写 README 的 GitHub 压缩包地址，启用后从聊天右侧栏打开圆桌会议。
- ZCode 添加 GitHub 仓库为市场，安装并启用 `roundtable-meeting@roundtable-desktop`。更新时刷新同一个市场并更新插件。首次使用按宿主界面授权会话投递。右侧栏负责用户操作，后台扩展负责关面板后的原会话唤醒。ZCode 4.1.2 重启后，有待处理点名时需先打开一次原聊天，以恢复宿主对该聊天的投递。插件会重试，用户无需再次入会或重新点名。

### 执行顺序

1. 记录本机宿主版本、可用测试模型与插件加载方式。先分别做最小验证：挂载共享 UI、识别所属聊天、触发草稿首轮、关闭面板后向原聊天投递、原聊天忙时接收第二次投递。DSH 从右侧栏扩展打开；ZCode 点击左侧导航的「圆桌会议」，在当前聊天的右侧栏打开共享面板。两端都从空白聊天开始。
2. 在 `plugins/DSH`、`plugins/ZCode` 提供各自的安装包与宿主桥，复用 `Client/roundtable-panel` 的 UI 和已有参会逻辑。路由、点名受众和消息处理指引遵循 [004 插件设计](../../004-EventBus事件总线/Plugin/design.md)。为宿主新增的实现集中在面板挂载、会话身份、消息投递和生命周期。
3. 接通入会、模式切换、回复和退会，在本机安装并重启对应宿主。DSH 选用 DeepSeek 分组的 DeepSeek-V4.1-Flash，默认 Off；需要复核模型是否遵循工具指引时可用 Low 重测。ZCode 选用 CLIProxy 分组的 glm-5.4，思考强度为低。验收时记录实际使用的档位。用真实桌面、真实本地圆桌服务和 Web 页面跑以下场景，最后回归受影响的共享逻辑与 Codex 适配。
4. 在 [004 验收文档](../../004-EventBus事件总线/testPlan.md) 按宿主记录版本、模型、实际操作、服务端与原聊天的可观察结果。记录点名到原聊天读取、再到公屏出现回复的耗时，以及点击退会到服务端确认和本地收尾的耗时；缺少时间戳的环节注明测量边界。

### 每个宿主的验收条件

| 场景 | 通过条件 |
| --- | --- |
| 空白聊天入会 | A、B 各自打开面板。A 选择模型与档位后点击入会（ZCode 允许一次宿主代发确认），服务端确认后面板自动显示已入会，首轮发生在 A 并保留所选配置。B 仍能独立选择会议。A 已入会时不能重复加入，退会后能立即换会。 |
| 关面板定向唤醒 | A、B 均入会，关闭 A 的面板并切到 B。在 Web 用唯一标记点名 A，只有 A 被唤醒。通知使用「圆桌有来信，请调用 meeting_next」，A 用无参工具领取并回复。Web 只在会话实际读取后显示「正在处理」。 |
| 原聊天正忙 | A 处理第一条点名时再点名 A。记录宿主实际排队或延迟行为，核对两条消息均能处理、回复可对应，无串话、丢失或重复回复。 |
| 两种模式与目标 | 从 Web 和面板分别发起切换并核对确认结果。来信唤醒无待办立即返回；持续参会使用最长 30 分钟的等待，有待办立即返回。持续模式入会或切入时，在首次 next 前按指南处理目标；宿主无法自动创建时给用户手动目标示例。切回或退会时只收尾本次圆桌创建的目标。 |
| 退会与恢复 | 覆盖两种模式以及面板、Web 两个退会入口。持续模式中，服务端确认后原会话等待中的 next 立即返回已退会；唤醒模式空闲且无目标时保持安静。核对成员、绑定、目标和 B 的状态。重启宿主后检查已入会者可恢复原绑定、已退会者不会重新入会。 |

### 无人值守执行与交付

可自行启动本地服务、创建测试会议及聊天、安装本地测试包、操作并重启 DSH 和 ZCode。某一宿主遇阻时，保存最小复现、核对宿主支持的其他入口，并继续完成另一宿主及可独立验证的场景。遇到必须由用户完成的登录、授权或可能丢失现有用户工作的操作时，暂停该项。实测结果按「通过、失败、受阻」记录；普通 MCP 入会成功不能替代插件验收。

完成时报告两个插件各自的安装位置、测试结果、可用能力与遗留问题。交付范围为本地开发和验收，发布、推送、创建分支、提交以及旧版兼容按项目约定另行确认。

## Antigravity App 桌面插件

在仓库根目录运行 `node plugins/build-desktop.mjs`。Antigravity 的安装源为 `.local/desktop-plugins/Antigravity/roundtable-meeting`，本机安装目录为 `~/.gemini/config/plugins/roundtable-meeting`。在宿主启用 `roundtable-meeting/meeting-wake` sidecar 后，它独立于侧栏接收通知，并借助宿主的 agentapi 投递到绑定的原聊天。已有聊天可从右侧栏 Plugins 菜单打开圆桌。空白聊天同样显示共用面板，用户选择会议并加入时，宿主在当前项目创建后台对话并向其发送该会议的确认请求。宿主未接受消息时，面板提供同一请求的入会指令，可复制到左侧空白聊天发送。确认入会时使用接收指令的真实对话 ID。
## Orca 桌面插件

1. `node plugins/build-desktop.mjs`
2. `orca plugin validate .local/desktop-plugins/Orca/roundtable-meeting`
3. `orca plugin dev load .local/desktop-plugins/Orca/roundtable-meeting --json`（或 `orca plugin install .local/desktop-plugins/Orca/roundtable-meeting`）；若返回 `approval_required`，用 `orca plugin dev load .local/desktop-plugins/Orca/roundtable-meeting --approve <fingerprint>`
4. Settings → MCP servers → From plugins 启用 `roundtable-meeting`
5. **新开**聊天（旧聊天不生效），调用 `meeting_*`
6. 面板选择站点、身份和会议，点击加入后搜索聊天并发送确认请求，或复制本次认领指令到指定聊天。已有完整私密邀请时直接在目标聊天调用 `meeting_attend`。确认后在面板查看绑定、切换接收方式和退会
7. 点名后确认被唤醒并回帖

`src/host.mjs` 仅解析本机 CLI 元数据及发送回执。`src/requests.mjs` 与共享 workspace 校验选择版本，保存待确认、投递状态和准入占用。已受理不重发，结果未知且有回执标识时只按原命令核对。指定或认领中断后从面板「入会未完成」复制指令到原聊天。确认接收方式时若服务端明确返回 410 且未完成的凭据仍匹配，释放占用并重新加入。直入走 Orca 独立的本机恢复记录，只能由原聊天以原邀请继续。等待页可直接返回当前站点的列表，不提交旧站点操作。只有确认入会后才能操作接收方式与退会。

GitHub 安装使用 README 中的版本化 npm 包。安装机运行包内的 `configure.mjs`，将本机 Node 和 MCP server 的绝对路径写入清单，再交给 Orca 校验、安装和授权。保留安装目录供插件启动 MCP。面板无网络访问，圆桌 HTTP/SSE 都由 trusted-worker 完成。终端型 agent 不能被 `agent send` 投递。插件级 MCP 只对新开的聊天生效。

## 共用参会与领取

`plugins/Codex/roundtable-meeting/participation.mjs` 是共享打包源。仓库内的 ZCode 直接入口保持相同实现。`node plugins/build-desktop.mjs` 把共享文件装入 DSH、ZCode、Antigravity 和 Orca 包，可用现有 `ROUNDTABLE_PLUGIN_OUTPUT` 指向隔离产物目录，核对各包与来源的内容一致。

后台订阅 `events` 负责提醒。来信唤醒在本地没有有效事件时用 `check` 核实，持续参会通过 `next?preview=true` 等待。两种方式先记下绑定和事件 ID，再调用 `read`。本地 SQLite 同一事务登记已交付事件和待确认告知，移除事件引用。领取出错保留引用重试，重复结果只返回一次。默认会议行动交由回复或获准跳过完成。退出后清理该绑定的记录。
