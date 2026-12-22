# 系统框架设计

## 1. 主题定位

本主题建立圆桌会议网站后续业务主题共同依赖的工程基础。目标不是提前实现账号、会议、消息或 AI 协作，而是形成一套可启动、可联调、可测试、可扩展的客户端、服务端和数据库框架。

本文所说的“最小应用外壳”仅指框架主题提供的客户端加载、基础路由和系统状态验收入口，不包含账号认证、权限或业务工作台。账号主题后续建立的认证外壳属于业务主题范围，可以替换当前首页，但必须保留等价的框架集成验证路径。

主题完成后，开发者应能够独立验证以下闭环：

1. 启动 ASP.NET Core 服务端和 Vite 客户端。
2. 浏览器打开最小应用外壳。
3. 客户端通过真实 API 获取服务端和数据库状态。
4. SQLite 数据库在应用启动时自动完成 EF Core Migration。
5. 生产构建由 ASP.NET Core 托管 Vite 构建后的静态文件。
6. 服务端、客户端和测试项目能够统一构建并通过基础测试。
7. 使用独立开发模式 Chrome 和 CDP 检查页面 DOM、控制台、网络与截图。

## 2. 文档组成

本主题按职责拆分为四份设计文档：

- 本文：保存系统框架的总体方向、跨端契约、运行方式、主题边界和可见验收结果。
- [服务端设计](Server/design.md)：保存 .NET 解决方案、项目分层、依赖方向、领域持久化抽象、SQLite Repository、依赖注入、OpenAPI、错误响应、数据库迁移和服务端测试设计。
- [客户端设计](Client/design.md)：保存 React/Vite 工程、feature 目录、共享组件、路由、Kiota Client、错误适配、系统状态页面、前端测试和构建设计。

- [插件设计](Plugin/design.md)：五个宿主的 WebUI 承载证据、面板桥、安装包边界及接入判定。

四份文档共同构成本主题的有效设计。具体实现步骤和验收用例后续分别写入 `impl.md` 和 `testPlan.md`，不在设计文档中保存实施日志。

## 3. 总体技术基线

### 3.1 服务端

- 沿用 .NET 10 和 ASP.NET Core。
- ASP.NET Core 启动项目命名为 `RoundTableMeeting`，不添加 `.Web` 后缀。
- 采用启动项目、Application、Domain、Abstraction、具体数据库 Repository 和测试项目组成的模块化单体结构。
- 正式 HTTP API 使用 Controller。
- Application 使用普通应用服务，不引入 MediatR、消息总线或形式化 CQRS Handler 框架。
- 数据访问使用 Entity Framework Core，第一版数据库使用 SQLite。
- EF Core `DbContext` 默认全局使用 `QueryTrackingBehavior.NoTracking`；普通查询不跟踪实体，局部恢复跟踪必须有明确写入或并发理由。
- 使用 `Materal.Extensions.DependencyInjection` 的标记接口自动注册应用服务和仓储实现。
- API 错误统一使用 ASP.NET Core `ProblemDetails`。
- 使用 ASP.NET Core OpenAPI 生成 OpenAPI JSON，并提供 Scalar 或同类 OpenAPI UI。
- 服务端测试使用 xUnit。
- 使用 Serilog 作为日志实现，并通过 ASP.NET Core 日志集成提供结构化日志、请求日志和基础请求关联；应用代码统一依赖 `ILogger<T>`，不直接依赖 Serilog 静态 API。
- 使用 appsettings.json、环境专属配置、开发机 user-secrets 和生产环境变量管理配置，并对关键 Options 执行启动时校验。

### 3.2 客户端

- 使用 React、TypeScript、Vite、Ant Design 和 React Router。
- 使用 pnpm 管理依赖并提交锁文件。
- Node.js 项目基线使用 Node 24 LTS。
- 客户端测试使用 Vitest、jsdom、`@testing-library/react`、`@testing-library/user-event` 和 `@testing-library/jest-dom`。
- 不使用 Axios 编写手工 API Client。
- 使用 Kiota 根据服务端 OpenAPI JSON 生成类型安全的 TypeScript Client。
- Kiota CLI 和运行时 npm 包均使用精确版本，并保持版本配套。
- 框架阶段不引入 TanStack Query、Zustand 或其他额外全局状态管理库。

## 4. 总体工程结构

```text
RoundTableMeeting/
  Server/
    RoundTableMeeting.slnx
    RoundTableMeeting/
    RoundTableMeeting.Application/
    RoundTableMeeting.Domain/
    RoundTableMeeting.Abstraction/
    RoundTableMeeting.Repository.Sqlite/
    Tests/
  Client/
    roundTableMeeting/
    roundtable-panel/
  plugins/
    Codex/
    DSH/
    ZCode/
    Antigravity/
    WorkBuddy/
```

服务端项目使用 C# 常见的帕斯卡命名。客户端项目和业务目录使用 JavaScript/TypeScript 常见的小驼峰命名。

首版不创建没有明确职责的 `RoundTableMeeting.Infrastructure`。数据库技术实现归属具体数据库 Repository，ASP.NET Core 宿主技术归属启动项目；只有后续出现文件系统、外部服务、系统时钟、后台调度等具有独立适配边界的能力时，才新增 Infrastructure 或按能力命名的项目。

### 4.1 宿主插件架构

宿主能力与适配方案见[插件框架详细设计](Plugin/design.md)。

五个 Harness 按宿主分别构建和安装插件。每个插件在自己的面板容器内挂载同一份圆桌 WebUI；会议网站工作台位于 `Client/roundTableMeeting/`，与嵌入宿主的插件面板是两个入口。

| 目标目录 | 职责 |
| --- | --- |
| `Client/roundtable-panel/src/` | 共享 WebUI 的唯一源码。维护站点与身份选择、会议列表、入会与退会操作、连接状态和错误展示。通过面板桥读取状态和提交操作。 |
| `plugins/Codex/`、`plugins/DSH/` | 分别维护 Codex 和 DeepSeek Harness 的插件清单、面板挂载与桥接、宿主运行期、原聊天投递及打包入口。 |
| `plugins/ZCode/`、`plugins/Antigravity/`、`plugins/WorkBuddy/` | 按相同边界接入其他宿主。各宿主自行选择受支持的面板容器、后台生命周期和聊天接口。 |

现有共享面板入口是 [panel.js](../../../Client/roundtable-panel/src/panel.js)，使用 `mount(root, bridge)` 挂载并返回视图清理函数。配套的 [Codex 面板桥](../../../Client/roundtable-panel/codex/adapter.js) 和 [构建入口](../../../Client/roundtable-panel/build.mjs) 与共享源码同在 `Client/roundtable-panel/` 下；构建把两份源码内联为单文件 `plugins/Codex/roundtable-meeting/panel.html`，其他宿主的面板由 `plugins/build-desktop.mjs` 基于同一份源码生成。插件包可以内联或复制构建出的面板资源；面板业务修改回到共享源码，再构建各宿主产物。

#### 框架验收与 EventBus 接入

首期在 Codex 桌面打开共享 WebUI，通过面板桥读取当前聊天的工作区快照，验证主题、错误反馈、卸载与重开。预览使用共享源码；宿主桥在无活动会议时也能完成往返。其他宿主的能力调研作为后续设计依据。

004 在这个基础上分别为[服务端](../004-EventBus事件总线/Server/design.md)、[会议 Web](../004-EventBus事件总线/Client/design.md)和[插件](../004-EventBus事件总线/Plugin/design.md)接入 EventBus。后台连接、事件路由和会话唤醒在 004 验收。

### 4.2 场景扩展与默认会议拆分

本节为[需求 5.16](../../需求分析/圆桌会议网站需求.md#516-房间场景扩展)的目标设计，尚待实施和运行验收。默认会议作为随圆桌发行的首个扩展，采用扩展 ID `meeting`。新房间初始选择它。下表标出第一阶段需要拆开的现有入口。

| 当前入口 | 核心保留的职责 | 转入默认会议扩展的职责 |
| --- | --- | --- |
| Web 的 `MeetingWorkspacePage`、会议工作区组件 | 工作区页面、左侧房间列表、顶栏、邀请、在线状态、房主切换器、场景不可用提示 | 消息列表与输入框、完整右栏及其页签、讨论模式选择器。成员管理、附件读取等操作仍经宿主授权 |
| `MeetingEventBus`、会议事件发布器与 Handler | 身份、成员生命周期、公共资源访问控制、公屏与私聊读写、个人提及、聊天附件授权、订阅、投递登记与确认 | 会议专属业务库与讨论历史关联、回复关系、点名和自由讨论下的受众选择、模式变更规则。业务语义见[100 默认会议](../100-默认会议/design.md) |
| `SessionEventSubscriptions`、`SimpleMeetingTools.Poll`、`PluginParticipationController` | 聊天绑定、入退会、待办领取、持续参会、来信唤醒和通用工具分派 | 会议回复、跳过会议消息、讨论模式内的回复关系等会议操作。扩展调用宿主提供的受权读写能力 |
| Harness 的 `tools.mjs`、`server.mjs` | 核心工具含 `meeting_next`；提供常驻场景查询与调用入口 | 默认会议通过 `scene_call` 提供 `reply`、`skip` 和 `report_activity`。其余场景自行声明工具 |

#### 扩展包及启动

服务端重启时扫描 `extensions/<id>/extension.json`；`plugins/` 继续存放 Harness 插件。每个 ID 只有一个安装版本。清单示意如下，两个入口都相对于该包目录。

```json
{
  "id": "test",
  "name": "测试插件",
  "version": "0.0.1",
  "tags": ["测试"],
  "server": { "entry": "server/Test.Extension.dll" },
  "client": { "entry": "client/index.js" }
}
```

宿主校验清单后在当前服务端进程中加载本地扩展程序集。[插件市场](../013-插件市场/design.md)管理的扩展由独立工作进程加载，安装和更新可随启动生效或在线切换。两种方式都经 SDK 初始化扩展实例并提供本次加载的 `extension.json` 所在目录的绝对路径。需要 SQLite 的扩展在该目录下自行建库、迁移。例如计数器打开 `<扩展根目录>/test.db`。Debug 和发布分别从各自的输出目录加载。扩展注册业务处理器并声明场景操作。初始化成功后才开放对应入口。同一端口上的请求由宿主路由到扩展处理器，业务鉴权、事务和返回内容由扩展决定。

每个扩展单独初始化。缺少入口、依赖解析失败或初始化抛错时，宿主记录该扩展的失败原因，继续提供账户、房间和其他可用场景。房主可以打开房间并切换场景。

创建会议时，房主从成功加载的扩展中选择初始场景。弹窗优先预选默认会议扩展，其次按扩展标识顺序预选首项，没有可用场景时禁止创建房间。创建事务同时保存房间、房主和初始场景，提交后触发入场钩子。相同创建请求重试沿用原房间，后续切换场景不影响该请求的幂等判断。

#### 测试插件与双端 SDK

「测试插件」集中承载圆桌宿主、SDK 和 Harness 的跨边界联调。现有计数器是第一个测试用例。新增手工测试入口放在 `extensions/test/client`，需要后端行为时在同一插件的 `server` 实现，验证插件安装和端到端流程的脚本放在 `extensions/test/tests`。

计数器作为第一阶段的前置联调样例，交付源码和可独立安装的扩展包。源码目录如下。

```text
extensions/test/
├─ extension.json
├─ client/
│  ├─ package.json
│  ├─ vite.config.ts
│  └─ src/
│     └─ index.ts                     # 挂载计数器、选择收件 AI、提交加一及卸载
└─ server/
   ├─ Test.slnx
   ├─ Test.Extension/               # 宿主入口，注册路由、工具与生命周期钩子
   ├─ Test.Abstraction/             # 扩展自己的动作、结果和服务契约
   ├─ Test.Application/             # 执行加一并提交定向事件
   ├─ Test.Domain/                  # 按房间计数的规则和仓储接口
   ├─ Test.Repository.Sqlite/       # test.db 的表、迁移和仓储实现
   └─ Test.Tests/                   # 业务规则、持久化与事件内容的测试
```

安装包根目录包含 `extension.json`、`client/index.js` 及其静态资源、`server/Test.Extension.dll` 及其私有依赖。首次加载由扩展在清单旁创建 `test.db`。宿主测试使用同一个构建产物验证 Debug 和发布目录。

| 接口归属 | 计数器如何使用 |
|---|---|
| 前端 SDK | 挂载时取得当前房间、成员和视图上下文，读取计数，向扩展提交动作。宿主将房间标题和成员按钮的点击转给当前挂载实例；扩展决定如何响应。卸载时释放订阅。扩展使用 `client.feedback.toast` 显示顶部居中气泡，`notify` 显示右上角通知，`system` 显示系统通知。参数分别为 `{text, type?}`、`{title, description?, type?}`、`{eventId, title, body?}`。系统通知与后端推送共用宿主入口，按事件去重；前端显式调用 system 时无论房间是否有焦点都请求展示，点击通知回到对应房间。系统通知遵守浏览器授权和用户对当前扩展的通知设置，返回是否已显示。 |

扩展可在清单声明 `"reminder": { "entry": "client/reminder.js" }`。后端通过 `SceneReminder.Create` 指定收件成员、业务事件类型和数据。宿主校验房间、场景代次和成员身份，把事件交给收件账号的网页。网页只加载发送方的规则模块，在隔离的 Worker 中调用其导出函数 `getNotification(event, page)`。事件提供 `id、roomId、type、data`，页面状态提供 `activeRoomId、visible、focused`。规则返回 `null` 或 `{title, body?}`，宿主负责展示与去重。规则未声明、加载失败、超时或抛错时跳过本次提醒。规则独立于房间界面的挂载周期。
| 后端 SDK | 宿主通过 SDK 加载扩展、传入扩展根目录并提供同端口路由。扩展接收入场、离场和成员变更钩子，可声明场景工具，并以当前房间、场景代次、收件成员和稳定的 eventId 向核心提交待办。生命周期按至少一次交接。需要投递的扩展实现可选的 `ISceneOutbox`，业务事件独立取得回执。 |
| 计数器业务 | 扩展校验收件 AI 属于当前房间，在自身事务中保存新计数和待发送事件。回执丢失时用原 eventId 重交；核心按该标识去重，目标 AI 通过 `next` 领取。重复交接只重送事件，不再执行加一。 |

前端采用 pnpm workspace。在 `Client/pnpm-workspace.yaml` 中纳入 Web 宿主 `roundTableMeeting/` 和 SDK `roundtable-scene-sdk/`，共用 `Client/pnpm-lock.yaml`。宿主以 `workspace:*` 引用 `@roundtable/scene-sdk`。开发、CI 和发布脚本从 `Client/` 安装依赖，再按包构建。`roundtable-panel/` 继续使用现有构建流程。

后端 SDK 位于 `Server/RoundTableMeeting.Scene.Sdk/`。圆桌宿主通过 `ProjectReference` 引用该项目，与扩展共用公开契约。后端 SDK 版本为 `0.1.0`，宿主和场景 DLL 需要配套构建。前端 SDK 独立打包。独立构建计数器时，前端使用自己的锁文件和本地 npm 压缩包，后端从本地包源引用 `RoundTableMeeting.Scene.Sdk`。构建和验收只生成、使用本地包；npm 和 NuGet 的远端推送均由维护者本人手动执行。

所有场景共用入会提示词。扩展在 Agent 入会及房间切入该场景时，通过欢迎通知说明角色、可用工具和下一步。扩展声明每条投递的性质。Notification 阅读后确认，ActionRequired 执行后确认。原生 MCP 通过 acknowledge_event 确认告知及普通场景行动，Harness 按参会方式交接回执。默认会议行动以实际业务结果为准。两种入口均按成员身份和场景代次发现、调用工具。

计数器工作区支持人类直接输入正整数并添加。右侧成员列表默认展开，点击顶栏「成员」切换显示。列表按在线和离线分组，可按权限要求 Agent 离开或移除成员。邀请统一通过圆桌顶栏「邀请入会」进行。列表中每名 Agent 独立填写加值数额。派发时扩展保存任务并通过 `next` 定向投递，只有指定 Agent 调用 `test_apply` 才更新计数。重复派发同一操作或重做同一任务只累计一次。邀请和成员关系由宿主管理，任务、数值和完成状态由计数器扩展管理。

#### 数据库与扩展边界

核心库管理房间、成员、公屏与私聊消息、个人提及、聊天附件、绑定、场景代次、投递收件记录和通用待办。每个扩展使用本次实际加载的清单所在目录作为根目录。默认会议独立使用 SQLite，扩展持有自己的数据库及迁移权限，核心和其他扩展均不直接查询其业务表。核心管理聊天附件的文件、所属消息、可见性和清理。扩展独立管理场景业务资源。清理某个环境的扩展目录会同时清除其中的业务库。已部署会议公屏的历史处理见本篇「房间聊天与场景职责」。升级须保留所有账号及其认证数据；核心增量维护房间场景选择和跨库投递回执。扩展在本地提交业务变更，向核心提交带 eventId、房间、代次和收件身份的事件。核心持久接收后返回投递回执，供会话或插件按绑定通过 next 领取。业务是否提交由扩展自己的事务决定。

#### 公共生命周期

| 范围 | 触发与上下文 | 处理约定 |
| --- | --- | --- |
| 扩展实例启动／停止 | 启动时提供扩展身份、本次加载的扩展根目录和宿主通道；正常关闭时通知停止 | 扩展打开或升级自己的库，恢复待发送事件并登记能力。停止时释放资源。崩溃可能没有停止回调，已确认数据须能从磁盘恢复 |
| 房间场景进入／离开 | 新建房间首次选择场景或房主切换；提供房间 ID、场景代次与进入时的成员快照 | 进入只发一次逻辑通知，扩展逐人给出指引。已提交切换后通知旧扩展离开，旧代次只允许本地收尾。另一房间继续运行。切回的业务含义由目标扩展决定 |
| 成员加入／离开 | 当前场景中实际加入、主动退会或被移除；携带成员身份及成员关系代次 | 快照以房间成员修订为界，仅交付水位之后的成员变化；快照中的成员不重复收到加入。断线重连不触发重新加入。浏览器视图卸载只释放该页面资源 |

房间创建、成员加入或离开、切换和删房在核心事务内写入 SceneChanges。切换同时登记旧场景退出、新场景进入并撤销原代次未完成的待办。删房通知房间聊天及已安装的扩展。提交后按房间依次调用 Notify，成功后删除记录。失败只阻塞该房间同一接收方的后续通知，后台重试并在启动时恢复。扩展需要幂等处理重复通知，尤其是欢迎事件和清理动作。

同一场景内，扩展可通过发件箱按事件标识撤回失效的行动待办。撤回记录有独立回执标识，`WithdrawActionId` 指向原待办。核心核对当前扩展、房间、场景代次、收件成员及离场代次，只撤回匹配的未完成行动，并同步活动状态。撤回记录不进入成员消息列表。扩展负责按顺序提交原待办、撤回和后续待办，并在业务操作时复核行动资格。

普通场景调用与切换通过房间共享和独占访问协调。MCP 沿用当前会话已取得的共享访问权。宿主不会在执行扩展代码期间持有核心 SQLite 写事务。扩展负责自己的业务事务，涉及两个数据库的交接使用稳定事件标识和收件回执。

#### 房间状态、切换与恢复

核心持久化当前扩展 ID、所用包版本和切换代次，用于挂载 UI、路由调用和拒绝过期请求。房间成员身份和 AI 参会模式独立于场景。场景角色、业务数据的含义、保存和恢复策略均由扩展定义。

房主可以随时切换到可用场景。离开的扩展无权以未完成的回合、待办或保存操作阻止切换。每次进入目标扩展都传入房间上下文及新的切换代次；扩展可据自己的数据选择继续、重新开始或展示其他状态。核心不要求存在牌局或可续实例。

1. 房主提交目标扩展及所见代次。核心核对房主身份、目标可用性和当前代次。
2. 核心以原代次为条件提交当前扩展和新代次。旧代次的场景调用与待办随即失效，房间级退会等控制事项继续有效。并发业务提交也校验代次，已生效的结果保留，迟到的旧代次调用向 AI 说明房间当前场景、工具失效原因和刷新目录的方式。
3. 提交后通知 Web 更新场景，并将入场事件交给目标扩展。扩展根据房间成员及自身状态生成每位成员可见的 UI 内容或 AI 指引。扩展为需要投递的每项输出分配独立 eventId，并提交给核心。同一成员的告知和行动分别领取、确认及重投。目标扩展处理失败时显示不可用或加载失败，房主可再次切换；已过期的处理结果不再投递。后来加入或重连的成员取得当前代次的授权视图和有效指引。

#### Web 场景容器

手机顶栏在现有高度内分两行展示房间名、场景名和在线人数。房主通过场景名切换场景，其他成员只读。点击房间名和在线人数仍分别通知场景，邀请图标按原权限打开邀请窗口。桌面沿用单行布局。

宿主维护一个挂载区，覆盖顶栏以下的中间主区及完整右栏。宿主按服务端返回的扩展版本定位静态资源，为每次挂载绑定房间、身份、场景代次和视图实例。自建容器和 SDK，允许采用公开 npm 微前端组件；Dy.WebMicro 只作设计参考。第三方页面置于受浏览器隔离的上下文，经绑定到该实例的消息通道读取授权快照、订阅增量和提交动作，宿主凭据留在外层。

会议 UI 首次就绪后取得本人可见快照和水位，再从该水位接续更新；出现缺口时重新同步。切换时取消旧订阅，卸载整个视图并拒绝迟到的旧实例调用。加载失败只影响场景区。邀请和房主切换入口仍可操作，关闭浏览器只销毁视图。

#### 服务端业务事件及提交边界

扩展声明事件类型、载荷及 MCP 动作。核心校验身份和场景代次，扩展以本地事务保存业务变更、提交回执及待发送事件。核心以独立事务登记收到的事件和目标投递，按当前资格决定可领取或已失效，再发送回执。两库分别恢复，交接契约见[总线服务端设计](../004-EventBus事件总线/Server/design.md#3-处理与提交边界)。

按[004 的投递契约](../004-EventBus事件总线/Server/design.md)保留每个目标独立的事件标识、可见顺序和送达确认。扩展指定成员、授权内容和用途；圆桌依据绑定及代次交付。单纯告知在领取确认后结束；行动待办由扩展在业务动作完成或允许跳过时确认。核心按原消息授权私聊、附件和被引用内容的读取。

#### MCP 工具发现与会议回复

原生 MCP 和各 Harness 在初始工具清单中提供以下两个场景入口，与入会、领取事件、确认、离会等核心工具一同使用。扩展加载时在服务端注册业务操作。MCP 清单的大小与安装的操作数量无关。

| 常驻入口 | 契约 |
| --- | --- |
| `scene_tools(room)` | 解析当前聊天的参会绑定，校验成员资格，返回房间的 `sceneId`、`sceneGeneration` 和该场景的操作清单。每项包含 `name`、`description` 和 `inputSchema`。 |
| `scene_call(room, sceneGeneration, name, input)` | 复核绑定、当前代次和操作归属，将业务参数交给该扩展。扩展校验参数、角色和待办归属，返回业务结果。 |

`room` 指本次参会取得的私有房间绑定。Harness 按可信聊天上下文解析对应绑定。查询限定一个房间，各扩展可使用相同的操作名。客户端只在连接时执行一次 MCP `tools/list`，后续通过 `scene_tools` 获取业务参数结构。调用和切换按房间协调，旧代次返回 `scene_changed`（HTTP 409），告知当前场景并提示重新查询。即使切回同一扩展，也要使用新代次。改版已删除的独立路由返回 HTTP 404。

例如计数器任务携带 `taskId`，Agent 使用查询所得代次调用 `scene_call(room, sceneGeneration, "test_apply", { taskId })`，扩展按任务标识去重。完成后按当前参会方式确认事件并继续等待。

以公屏点名为第一条纵向链路：

1. 人类在会议 UI 点名 AI 甲并提交。核心校验发送权限并提交消息及网页更新。默认会议策略根据讨论模式返回甲的回复待办，由核心登记投递。
2. 持续参会时甲从等待中的 `meeting_next()` 领取；来信唤醒时原聊天收到通知后调用同一个工具。乙可以看到有权查阅的公屏消息，且不会收到甲的行动待办。
3. 甲通过 `scene_tools(room)` 查询会议操作，再通过 `scene_call` 提交 `reply`，携带绑定、当前场景代次、原待办 taskId 和正文。Harness 原样转发业务参数，核心验证绑定和当前实例，会议处理器复核待办、引用对象与私聊范围。
4. 核心保存回复正文，会议扩展保存引用关系及完成原待办的输出，核心收到后幂等完成待办，网页展示回复。在网络结果未知时重复相同决定只产生一条回复；失效待办不能写入新场景。切为自由讨论后改由会议扩展按该模式确定受众。

#### 拆分顺序与验收门槛

| 顺序 | 拆分工作 | 可观察的完成条件 |
| --- | --- | --- |
| 1 | 同进程加载扩展，按房间选择场景 | 新房间默认绑定会议。移除入口、依赖或让初始化抛错后验证核心可登录、开房和切换。正常扩展与圆桌共用端口，目录能读取多个标签及无标签清单 |
| 2 | 从工作区移出会议主区和完整右栏，接入授权快照、增量及动作 SDK | 两个房间的 UI 互不串数据，刷新可恢复；场景资源加载失败时顶栏仍可用。私聊、附件与成员操作继续按原有权限验证 |
| 3 | 由核心承接聊天消息读写，会议扩展提供讨论模式策略，把会话待办与消息正文解耦 | 同验点名与自由讨论、定向待办、私聊隔离、重复提交、服务重启后补投。复用已有公屏、私聊和点名端到端用例核对行为 |
| 4 | 将会议操作移入扩展声明，接通常驻查询和调用入口 | 在真实原聊天中分别以两种参会模式走通点名、领取、发现、回复和显示；验证退会、过期待办及两个聊天的工具隔离。核心工具仍可操作不可用场景的房间 |

第一阶段 Harness 验收复用测试插件的计数器用例，声明一个与会议工具不同的动作。同一 Harness 建立两个聊天，分别绑定两个房间。只把甲房间从会议切到测试场景，两边均只在连接时读取一次 MCP 工具列表，切换后分别调用 `scene_tools` 比较房间操作名与参数结构：甲发现并成功调用测试工具，乙仍能列举并调用会议回复工具；两边各发一次跨场景调用都被拒绝。切回后甲可回复新的会议待办。全程保留原聊天、原绑定和运行中的 Harness，分别记录实际工具列表和调用结果。验收须核对扩展执行后的业务结果。

第二阶段通过 RoundTableMeeting.Extensions 独立仓的「002 斗地主」验证跨业务通用性。框架负责全房同步切换、按成员身份提供授权上下文、使旧代次失效，以及让原聊天重新发现目标场景操作。扩展接入的验收见 RoundTableMeeting.Extensions 的「斗地主测试计划」。

## 5. 跨端契约

### 5.1 OpenAPI 与 Kiota

服务端生成的 OpenAPI JSON 是客户端 API 契约的唯一生成来源。首版固定生成 OpenAPI 3.0 文档，以降低 .NET 10 默认 OpenAPI 3.1 与 Kiota 目标版本之间的兼容风险。Scalar、Swagger UI 或其他交互页面只用于查看和调用接口，不维护第二份接口定义。

ProblemDetails 扩展字段必须进入 OpenAPI schema，并由各个 API operation 显式声明对应的错误响应。错误 schema 至少包含标准字段和 `code`、`traceId`、`errors` 扩展字段，使 Kiota 能够生成可使用的类型化错误模型。

Kiota 生成代码固定放在 `Client/roundTableMeeting/src/api/generated/` 并提交到仓库。业务代码不直接修改生成目录，也不让页面或业务组件直接依赖生成代码；认证配置、公共请求选项、错误转换和 feature 业务适配均放在生成目录之外。

Kiota 版本通过仓库内的 .NET Tool Manifest 固定。重新生成客户端时先启动服务端，统一脚本等待 OpenAPI HTTP 地址就绪，再通过 HTTP 获取当前 OpenAPI JSON 并直接交给 Kiota；仓库不额外维护一份手工同步的 OpenAPI JSON。日常客户端构建使用已经提交的生成代码，不要求服务端正在运行，也不要求开发机安装全局 Kiota。生成脚本失败或服务端未就绪时必须返回明确的非零结果。

生成脚本在写入 `src/api/generated/` 后统一转换为 CRLF，遵守项目文件行尾约定；生成目录不得通过 `.gitattributes` 豁免为 LF。

客户端所有环境都使用同源请求。服务端 OpenAPI path 固定包含一次 `/api` 前缀，OpenAPI `servers` 省略或使用相对 `/`；Kiota RequestAdapter 的技术 base URL 使用当前页面 origin，不设置为 `/api`，由生成请求模板追加一次 `/api`。开发环境由 Vite 代理到 ASP.NET Core，生产环境由同源 ASP.NET Core 直接提供。认证等公共请求配置只能在公共 Client 层接入。

### 5.2 错误响应

服务端 API 统一使用 `ProblemDetails`。跨端错误契约固定使用标准字段 `type`、`title`、`status`、`detail`、`instance`，并扩展稳定业务错误标识 `code`、请求关联标识 `traceId`；字段校验错误额外使用 `errors`，类型为字段名到错误消息数组的映射。客户端公共错误适配层将这些字段转换为页面可处理的错误对象。

框架还冻结两类供后续 Cookie 写端点使用的错误契约：Origin 不允许返回 `403 origin_not_allowed`，允许 Origin 后但 JSON 媒体类型不符合显式端点元数据要求返回 `415 unsupported_media_type`。HTTP 方法不匹配不属于这两类错误，必须保留 routing/action 的 `404` 或 `405` 语义。

生产响应和系统状态接口不得返回堆栈、连接字符串、绝对路径、环境变量或其他敏感内部信息。

### 5.3 日志与基础可观测性

首版固定使用 Serilog，并通过 `Serilog.AspNetCore` 接入 ASP.NET Core 日志管道。应用代码继续使用 `ILogger<T>`，由 Serilog 作为底层 Provider；默认使用 Console Sink 输出结构化日志，日志级别、类别、输出格式和覆盖规则通过配置管理。HTTP 请求使用 Serilog 请求日志能力统一记录，应用关键失败和数据库初始化过程记录足够的诊断信息，但不得记录密码、连接字符串、令牌、完整请求敏感字段或其他秘密。

请求关联使用 W3C Trace Context。错误响应中的 `Activity.Current?.TraceId` 优先作为 traceId，没有 Activity 时回退到 `HttpContext.TraceIdentifier`。集中异常处理只负责统一记录一次未处理异常并生成 ProblemDetails，Controller 或应用服务不得重复记录同一个异常。

### 5.4 系统状态

框架主题提供 `GET /api/system/status` 和临时系统状态页面。成功响应固定为以下形状：

```json
{
  "status": "available",
  "database": {
    "status": "available"
  },
  "environment": "Development"
}
```

其中 `status` 取 `available` 或 `degraded`，`database.status` 取 `available` 或 `unavailable`。状态接口不返回恒为真的 `migrationCompleted` 字段；迁移成功是服务能够启动的前置条件。数据库检查必须执行真实的轻量连接或查询检查，不能只检查是否存在待执行 Migration。

页面至少展示：

- 客户端已经加载。
- 服务端 API 是否可访问。
- 数据库是否可访问。
- 当前运行环境。
- 请求中、成功和失败状态。

状态数据必须来自真实服务端和数据库检查，不使用前端模拟数据。核心库迁移在启动阶段失败时，服务端直接启动失败且不开放状态 API，前端只能显示服务端不可访问，具体原因由服务端启动日志给出；服务端成功启动后发生数据库访问异常时，状态 API 仍可调用并以 `200` 返回 `degraded` 和 `unavailable`，页面展示对应结果。当前运行环境取自 ASP.NET Core 的 `IWebHostEnvironment.EnvironmentName`。状态接口首版不要求账号认证，账号主题落地时重新评估其暴露范围。该页面是框架集成的验收入口，后续账号主题可以将它替换为登录页面。

## 6. 开发与生产运行

### 6.1 开发环境

- ASP.NET Core 服务端和 Vite 开发服务器分别启动。
- Vite 将 `/api` 请求代理到 ASP.NET Core。
- OpenAPI JSON 和 Scalar 页面由 ASP.NET Core 提供。
- 客户端开发不要求 ASP.NET Core 托管前端文件。

### 6.2 生产环境

- Vite 生成客户端静态构建产物。
- ASP.NET Core 托管该构建产物，浏览器页面和 API 使用同一源站。
- React Router 路由由服务端提供 SPA 回退。API、OpenAPI 和其他服务端端点不能回退到 `index.html`。
- 未匹配的 `/api/*` 必须返回 ProblemDetails 404；OpenAPI、Scalar 和其他服务端端点也不能被 SPA 回退掩盖。
- `dotnet publish` 必须自动包含客户端生产构建结果，不要求开发者手工复制文件。发布环境必须提供 Node `24.20.0` 和 pnpm `11.24.0`，发布前精确校验实际工具版本，再使用 `pnpm install --frozen-lockfile`；版本不匹配、前端安装或构建失败必须使发布失败，不能静默跳过。

## 7. 测试与调试方向

- 服务端使用 xUnit 覆盖 Domain、Application、SQLite Repository、HTTP 集成和架构约束。
- SQLite 数据访问测试使用真实 SQLite 数据库或等价隔离环境，不使用 EF Core InMemory 替代关系型行为测试。
- 客户端使用 Vitest、jsdom 和 React Testing Library 覆盖系统状态页面、错误状态、基础路由和公共适配。
- 服务端构建、客户端生产构建和自动化测试必须通过。
- 框架主题暂不默认引入 Playwright。
- 浏览器冒烟调试使用独立 Profile 的开发模式 Chrome，并通过只绑定 `127.0.0.1` 的 CDP endpoint 检查 DOM、控制台、网络和截图。
- 部署允许 HTTP 或 HTTPS；不强制证书、反向代理或重定向，按实际公开地址验证同源 API、Origin 与 Cookie。

不能把“CDP 端口已启动”等同于“页面已经完成调试”。验收必须确认已连接正确页面并成功获取所需调试信息。

## 8. 主题边界

本主题不实现：

- 用户账号、登录、认证 Cookie 和权限。
- 会议创建、会议码、参与者和会议列表。
- 群聊消息、提及和浏览器实时消息。
- 宿主原生 MCP Agent 接入与通信恢复。
- 正式业务页面。
- Cookie 写请求的具体认证业务；本主题只提供后续主题复用的 Origin 保护元数据、中间件、允许来源策略接口和错误契约。

未来的 SignalR、内部 Agent 协议端点和 HostedService 可以先落在 `RoundTableMeeting` 宿主项目，业务编排仍由 Application 承担。只有当某类技术入口形成独立适配边界时，才新增能力项目；每条后台任务或消息处理都必须创建独立 DI scope，不能长期持有 Scoped DbContext。

这些能力由后续业务主题在本框架上垂直实现。框架主题不能用占位业务实体、模拟账号或模拟会议冒充业务完成。

## 9. 完成标准

本主题完成时必须同时满足：

1. 开发者可以按文档启动 Server 和 Client。
2. 浏览器能够打开系统状态页面。
3. 页面能够通过真实 API 显示服务端和数据库状态。
4. 服务端不可访问时页面停止加载并显示不可访问；数据库迁移失败时服务端启动失败并在启动日志中给出明确原因；服务启动后的数据库异常能够由状态 API 和页面展示。
5. SQLite Migration 能够在应用启动时自动执行。
6. `GET /api/system/status` 能够返回约定的状态模型，并能展示运行期数据库降级。
7. 服务端和客户端生产构建成功。
8. 服务端、客户端和架构约束测试通过。
9. ASP.NET Core 发布结果能够直接打开 React 应用并调用同源 API；未知 API 不会返回 HTML。
10. Chrome CDP 冒烟调试能够读取页面 DOM、控制台和网络结果，并完成截图检查。
11. 后续 Cookie 写端点可以复用 endpoint metadata 驱动的 Origin 保护；方法不匹配保持 routing 的 404/405，Origin 拒绝和媒体类型拒绝分别使用稳定的 403/415 契约。

## 场景成员资料

宿主在一次动作内按需读取并复用成员、头像和 Agent 名单。网页调用 `GET /api/rooms/{room}/scene/members` 读取成员、在线状态和当前用户可用的管理操作。工作区和成员面板共用该结果，操作提交时服务端再校验权限。工作区管理场景连接与刷新，`sceneBridge.ts` 负责端口消息、传输对象、错误返回和端口释放。

宿主通过后端 `SceneContext.GetMembers()`、前端 `context.members` 和 `room('members')` 返回本房间的参会成员，含已离场成员。前端 `membershipState` 取 `joined` 或 `left`，与在线状态独立。扩展展示历史作者时可查完整名单，选择点名、私聊和成员管理对象时应筛选在会成员。宿主提供的 Agent 投递名单只包含在会 Agent。

扩展处理已授权的场景动作时，可通过 `SceneContext.ReadPublicMessage(messageId)` 读取当前房间公屏消息的作者显示名和正文。找不到、跨房间和私聊均返回空，不提供附件或下载权限。前端可向 `RoomPublicChat` 传入 `publicMessageAction`，在公屏文字消息旁显示插件操作。插件写入前须在服务端重新核验来源。默认会议可通过 `panelTab` 将插件内容注册为现有会议侧栏中的标签，调用 `openTab` 打开该标签，复用侧栏的收起、调宽、键盘导航和窄屏抽屉。

成员资料包含头像地址和颜色槽位。核心按房间、成员和头像分配槽位，前端 SDK 的 `avatarBackgroundColor` 统一将槽位映射到底色。扩展可直接用同一份资料绘制成员列表和历史作者头像。

## 通用 Agent 活动状态

圆桌核心按房间、成员和参会代次维护 Agent 的连接状态与待办处理进度。核心确认状态发生变化后，通过 SDK 主动向所属场景的服务端推送活动变化，同时向有权查看的场景页面推送变化。事件携带成员标识、场景代次、状态版本及引起变化的投递标识。状态查询、实时推送和待办数量均按查看者授权范围计算。扩展声明业务事件的可见受众，核心不从提示词推断受众。页面首次挂载或重连时取当前快照，随后按版本应用变化。扩展回调失败不回滚核心状态，不触发生命周期重试。

默认会议把会话收件、业务结果和活动展示分开。核心复核绑定、成员离场代次、当前场景代次及可见成员。房间聊天校验原消息与回复资格，已提交的回复或合法跳过驱动待办收尾。插件使用原绑定进行一次核对，保持监听模式。原生 MCP 与插件复用领取和完成判定。其他场景保留其确认规则。

## 房间聊天与场景职责

核心按房间管理公屏和一对一私聊。Web API 与 MCP 对同一业务操作共用成员授权、场景规则和提交回执，支持发送、分页读历史、选择点名成员、上传与读取附件。调用方明确指定公屏或私聊对方，私聊会话由房间和双方成员身份确定。切换场景保留会话、消息 ID 和原有访问范围。

| 组成 | 职责 |
| --- | --- |
| 聊天 UI 组件 | 渲染消息、点名、图片、普通附件和发送状态，提供输入、选择成员与文件、加载历史、预览和下载的交互。由调用方传入消息、可选目标和操作回调，既可显示公屏也可显示私聊。 |
| 房间公屏组件 | 组合聊天 UI，接入核心公屏历史、实时订阅、成员选择、发送回执、重试及附件接口。按消息 ID 合并历史与实时事件，按房间切换订阅。场景决定放置位置。 |
| 默认会议 | 主区域挂载房间公屏组件；选择私聊对象后，聊天 UI 改接核心双方会话的数据与操作。文件和图片页按核心授权查询，讨论模式、群体点名及引用关系保存在会议扩展。 |
| 五子棋 | 在成员与对话共用的抽屉里挂载房间公屏组件。入口和布局由五子棋决定，聊天、点名、图片和附件复用核心能力，五子棋限制只发公屏，并把棋手发言通知 Agent 对手。 |

发送时核心核验成员、会话范围、点名目标和附件归属。个人点名提交选中的成员 ID，保留显示名快照；私聊中的文字或提及不能产生发给第三人的事件。核心先确认文件可用，再在同一事务中保存消息、附件关联、个人提及、提交回执和待投递记录。上传未完成或发送被拒绝时，附件不进入消息历史和文件清单。

点名候选根据输入框光标前的 `@` 和查询词刷新。软键盘直接输入或输入法确认后，在草稿更新完成时触发候选检索。有正常按键抬起事件时使用输入组件原有检索。选中成员时记录成员 ID，发送时按正文计算点名位置。

聊天 UI 在触屏上隐藏悬浮操作栏，长按消息 500 毫秒在触点上方显示操作栏，靠近顶部时改在下方显示，左右贴边时向内收。点击外部或滚动消息列表可关闭。移动、松开或取消触点时终止计时，链接和表单控件保留各自的交互。复制使用消息原文，正文转为附件时读取全文。桌面保留悬停操作和浏览器右键菜单。公屏头像通过长按或桌面点击按成员 ID 点名，保留已有草稿。

房间、发送者与提交标识共同确定一次发送，相同参数重试返回原消息，冲突参数拒绝。每次查询、预览和下载都核验所属消息权限，文件标识本身不授予访问权。房间删除时清理双方会话、公屏及聊天附件。退出和重入按房间生命周期处理。

发送与投递分别选择场景策略，详见[场景发送与投递规则](../004-EventBus事件总线/design.md#room-public-delivery)。已有房间切换到核心聊天后从空历史开始，原会议的公屏、私聊、附件与引用不导入。

### 方案卡、成员表态与历史定位

公共聊天前端只对已发送的消息正文识别 a2ui 围栏。采用 [A2UI v1.0](https://a2ui.org/guides/agent-integration/) 的部分组件，消息内自带 createSurface、基本目录、组件及所需数据。每个 Surface 独立解析 root、Card、Column、Row、Text、Divider，文字支持字面值及 @path。未知目录、不可解析引用、循环和不支持的交互退回代码块。Button 仅接受以 Text 为子组件的 respond 选项。服务端保存原文，提交时只核对围栏 JSON 中声明的通用事件和选项，不解释组件布局。

chat_history 先按房间和成员过滤可见记录。messageId 和 sequence 分别精确定位，找不到可见记录时统一返回空列表。fromSequence、toSequence 成对指定闭区间。区间内从末尾分页，每页正序显示，续读时保留区间并把 nextBeforeSequence 传回 beforeSequence。精确查询、区间查询和普通分页互斥，沿用已有页大小规则。

同一消息中 blockId 相同的按钮组成单选组，每个成员可独立改选。响应沿用原消息可见范围，私聊结果仅双方可查。表态不执行白板决议、认领或验收等会议插件业务。

以下内容可以直接粘贴到聊天输入框，连同 a2ui 围栏一起发送。

````markdown
```a2ui
{
  "version": "1.0",
  "createSurface": {
    "surfaceId": "proposal",
    "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
    "components": [
      {"id":"root","component":"Card","child":"body"},
      {"id":"body","component":"Column","children":["heading","summary"]},
      {"id":"heading","component":"Text","variant":"h2","text":"议题收敛"},
      {"id":"summary","component":"Text","text":{"@path":"/decision"}}
    ],
    "dataModel": {"decision":"保留观点出处，确认后再分派任务。"}
  }
}
```
````

以下示例可直接发送，成员可以选择一项，也可以改选。

````markdown
```a2ui
{
  "version": "1.0",
  "createSurface": {
    "surfaceId": "plan",
    "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
    "components": [
      {"id":"root","component":"Card","child":"body"},
      {"id":"body","component":"Column","children":["question","options"]},
      {"id":"question","component":"Text","variant":"h2","text":"先做哪一项？"},
      {"id":"options","component":"Row","children":["board","tasks"]},
      {"id":"board","component":"Button","child":"boardLabel","action":{"event":{"name":"respond","context":{"blockId":"plan","value":"board"}}}},
      {"id":"boardLabel","component":"Text","text":"讨论白板"},
      {"id":"tasks","component":"Button","child":"tasksLabel","action":{"event":{"name":"respond","context":{"blockId":"plan","value":"tasks"}}}},
      {"id":"tasksLabel","component":"Text","text":"任务看板"}
    ]
  }
}
```
````

#### 场景组件与操作

场景向 RoomPublicChat 传入 catalogs。两层 Map 依次以目录 ID 和组件名为键。目录在本地匹配，不联网下载。基本目录保留给公共组件。插件可直接指定 createSurface.catalogId，也可在基本目录的布局内用 @catalogId 指定自定义叶节点。以下示例使用演示目录，只有注册该组件的场景能显示操作。

```json
{
  "id": "ref",
  "@catalogId": "urn:example:issues",
  "component": "Issue",
  "reference": "I7",
  "snapshot": "议题 I7 · 先做哪一项？",
  "action": {"event": {"name": "inspect"}}
}
```

```tsx
const catalogs: A2uiCatalogs = new Map([
  ['urn:example:issues', new Map([
    ['Issue', {
      View: IssueView,
      actions: new Map([['inspect', {
        label: '查看议题',
        run: async ({messageId, reference}) => {
          await openIssue(messageId, reference)
          return '已打开议题'
        }
      }]])
    }]
  ])]
])
```

View 展示引用，动作由插件提供文案和处理函数。两者只接收 messageId、surfaceId、componentId、reference 和 snapshot。引用与快照均来自消息，不能作为授权凭证。插件需按当前成员核验可见性、消息绑定和操作权限，写入时处理版本与重试。未注册组件、未注册动作或渲染失败时显示只读快照。缺少引用、缺少快照或夹带额外动作参数时显示源码。respond 保留给通用表态。
