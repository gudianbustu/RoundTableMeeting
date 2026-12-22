# 插件开发者工具实现

## 作者入口

[独立安装、MCP 配置及本地打包示例](../../../sdk/dev/README.md)随 npm 包分发。作者使用 Node.js 24、npm 和 .NET 10 SDK。包内提供模板、当前场景 SDK 本地 NuGet 包、前端类型声明、服务端 C# 契约源码、市场校验器和带 WebUI 的开发宿主。首次安装和构建可能要下载依赖。SDK 版本不匹配时使用与工程对应的工具包。

安装后运行 `npx roundtable-dev --help`。工作区默认取启动目录。AI 助手以 `node <安装目录>/node_modules/@roundtablemeeting/dev/dist/cli.js mcp --workspace <工作区>` 启动，工程路径相对该工作区。创建时目标目录必须不存在。一个示例流程如下。

| 顺序 | 调用 | 参数示例或用途 |
|---|---|---|
| 1 | dev_diagnose、dev_get_guide | 确认实际工作区、SDK、平台和开发流程 |
| 2 | dev_get_capabilities、dev_check_design | `{"capabilities":["actions","delivery"]}` 对照契约，返回测试建议和未识别能力 |
| 3 | dev_get_sdk、dev_get_example | 省略 symbol 查目录，传 client 或 ISceneExtension 读声明。示例含 greet 双端代码和 publicChat.source 公屏入口 |
| 4 | dev_create | `{"project":"hello","id":"hello","name":"问候"}` |
| 5 | dev_inspect、dev_build、dev_validate | `{"project":"hello"}`。构建和校验可另传 platform。构建直接执行工程的 build.mjs，校验只读成品 |
| 6 | dev_start | `{"project":"hello","additionalProjects":["away"]}`，away 为另建的可信测试工程。可省略附加工程。构建本机版后获取私有工作台链接 |
| 7 | dev_create_room、dev_add_member | 依次传 `{"name":"测试"}` 和 `{"kind":"agent","name":"小智"}`。首位人类为 alice，其他人类使用 human |
| 8 | dev_list_tools、dev_call | 先传 `{"actor":"小智"}`，再传 `{"actor":"小智","name":"greet","input":{}}` |
| 9 | dev_events、dev_snapshot、dev_replay | 按 actor 查看事件。快照反映当前房间、代次和成员。回放步骤同 dev_call，可另加 expectRejection |
| 10 | dev_open、dev_logs、dev_reload | 传人类 actor 生成一次性房间链接。查询诊断或重建已选工程并恢复在会身份 |
| 11 | dev_reset、dev_stop | 重置需要 `{"confirm":true}`。停止或正常结束会话会清理临时数据，不删除工程 |
| 12 | dev_check_release、dev_release_guide、dev_verify | 先检查成品，按指引由作者在本地使用 CLI 打包，最后传 `{"directory":"release","id":"hello"}` 核验目录、附件摘要和包结构 |

## 房间操作

从 `dev_snapshot` 取出当前 `roomId` 与 `sceneGeneration`，四个操作都要求这两个字段，额外参数如下。调用成功返回实际房间快照。重载响应的 scene 是房间保留的场景，未建房时报主场景。

| 工具 | 额外参数 | 路径与限制 |
|---|---|---|
| dev_leave | actor | 本人 POST meetings/{roomId}/leave，Agent 用原绑定调用 leave。不能让房主退出 |
| dev_rejoin | actor | 已离会人类用本人 Cookie 调用 rejoin。脚本 Agent 获新签名邀请并 attend，成功且 participantId 相同才更新绑定 |
| dev_remove_member | actor、target | 测试房主用站点 participants/{participantId}/remove 移出已知、在会的非房主成员 |
| dev_switch_scene | actor、sceneId | 测试房主 PUT rooms/{roomId}/scene 选择其他已加载场景，核对新 ID、代次，再读 scene_tools |

`dev_call`、`dev_replay` 的每一步及角色查询可带上述房间和代次。工作台提交所见值。场景与成员来自站点 scene、scene/members，`actors` 按成员 ID 与类别映射，缺失或没有可用绑定时标为 unknown，`members` 保留站点的成员状态。在线不等于已入会。身份变更、换房和重载使旧预览失效，兑换前再核实当前房间、成员与代次。串行队列不能阻止独立网页并发修改站点。

## 执行路径

- `sdk/dev/src/cli.ts` 和 `mcp.ts` 分别解析命令、注册 stdio 工具。会话在 `session.ts` 串行执行命令。命令行 start 与不同 MCP 进程互不共享测试实例。MCP 用 readOnlyHint 标注查询工具。事件读取会同步 Agent 监听状态，预览会生成一次性票据，均不标为只读。离会、移出、切场、动作与回放等可能改变或丢弃已有状态的工具标记 destructiveHint。
- `project.ts` 与仓库市场 CLI 共用 `sdk/market/scaffold.mjs`。生成的 Directory.Build.props 使 server 与同级测试工程从 sdk 还原到 server/obj/packages。build.mjs 显式传本地源和缓存路径，第三方依赖需同时补充可信还原源并保留配套 SDK。构建时生成 `dist/<RID>`。预检使用 MarketPack 的 validate，复用发行时的文件检查、压缩和接收端校验，无需私钥。作者通过本地 CLI 执行 pack，无需密钥。发布与订阅按[市场协议](../013-插件市场/impl.md)进行。
- `sdk-package.ts` 只读检查配套包、工程 sdk 目录与已还原缓存。对齐 nuspec、XML 和规范化的托管内容，忽略压缩方式、归档时间和已识别的构建标识。相同源码经 .NET SDK 10.0.116 与 10.0.405 编译可产生不同 IL，同版内容不同会提示用配套临时工程对照，原文件不变。直接 dotnet 可能沿用已污染的工程缓存，确认后仅清理该工程的 server/obj/packages 并重新还原，再运行 inspect。
- `web-entry.ts` 用 Acorn 解析实际成品入口，不执行模块，核对 mount 以及可选提醒模块的 getNotification 导出和本地绑定。静态无法确定的动态结果由真实挂载验证。网页 SDK 在 iframe 的 html 上标记 data-scene-state，失败还给 data-scene-phase。sceneVisible 仅表示内容出现，sceneMounted 表示已挂载，sceneFailed 报告 import、entry 或 mount 阶段。
- 主站 `RoomSceneWorkspace` 的 SceneFrame 在换桥前销毁旧桥。`sceneBridge.ts` 按端口绑定 sceneBrowserCapabilities 和传输取消信号。无 id 的 sceneFailed 直接通知父端显示 iframe，无 id 的 sceneDisposed 只通知释放。两者与可用的 MessagePort close 事件、组件卸载共用销毁逻辑，先使旧桥失效并移除监听，再解除换房守卫、释放录音和在途二进制请求并关闭端口。SDK 在 pagehide 关闭仍开放的端口前发送 sceneDisposed，普通 roomSwitchGuard(false) 继续只更新守卫。
- `guide.ts` 读取配套模板和声明，`examples/publicChat.ts` 编译成分发用单文件。网页发送和读取公屏分别用 chat_send、chat_historyPage，脚本 Agent 用 chat_send_public_message、chat_history。网页读公屏省略 peer，读私聊指定 peer，发私聊传 recipient。Agent 用 chat_send_private_message 指定 recipientParticipantId 或 recipientDisplayName，chat_history 按本人可见范围返回消息。通过 scene_call 或同名顶层 MCP 工具发言均可用 replyToMessageId 引用当前会话中本人可见的消息。
- `SceneLifecycle` 和 `SceneRuntime` 在核心事务中记录 enter、exit、memberJoined、memberLeft、roomDeleted。`SceneRoomChanges` 按房间顺序交接，成功后删除记录，失败可重投。`SceneNotice` 不含该记录的标识。插件可把成员从在会更新为离会，仅在转换成功时写入业务事件。离会后再次加入要重新生效。roomDeleted 使用空 GUID 代次，清理按房间定位。
- `SceneActivities.Publish` 直接发送 agent.activity，失败只记录诊断。按当前房间和代次内的 Member 与 ActivityId 比较 Version，丢弃旧状态。连接基态的 ActivityId 为空。EventId 只标识关联的待办，不能区分同一待办下的多个活动。Recipients 为 null 时公开，否则仅指定成员可见。`SceneOutboxWorker` 按投递 ID 调用 Acknowledge，表示宿主已接收或投递已失效，不能推断 Agent 已处理。
- `host.ts` 创建系统临时目录，复制站点和所选工程的本机成品，逐个核对加载的 ID 及版本，使用临时密码并绑定回环地址。宿主按现有机制加载部署者管理的本地插件。服务端脚本未做操作系统权限隔离。编译失败时旧宿主继续运行。重载时停止测试进程，保留原扩展目录，将业务数据复制到候选版本，加载和重连失败时恢复原扩展目录。调试重启会断开现有连接，必要时刷新预览。测试期间只保留当前房间的模拟身份。
- `actors.ts` 负责房间、身份、动作和回放。`site.ts` 仅连接指定回环地址，使用独立网页登录态执行人类动作，chat_ 使用网页房间聊天路由，使用原站点 MCP 的 scene_tools 和 scene_call 调用 Agent 动作。人类接口无工具枚举，需按前端操作名调用。Agent 事件只取当前待交付项，调用 acknowledge_event 并传 eventId 后才确认。工作台回放不替代模型判断。要验证真实模型行为，在人类预览房间中按现有流程邀请同机 Agent。
- `expectRejection` 只比较真实网页场景操作的 400 Problem Details.detail 或 scene_call 的 MCP 工具错误首段业务码。匹配返回 actor、name、rejected，计入 completed。人类网页 chat_ 操作与 acknowledge_event 带断言时不发请求。其他失败返回 isError，区分未声明预期的业务拒绝、拒绝码不符和意外成功，附从 1 开始的步骤号，既有操作保留。回放示例和 SDK 故障处理见[作者说明](../../../sdk/dev/README.md)。
- `workbench.ts` 只开放本地调试接口。工作台入口凭据通过地址片段传递，页面移除片段并在当前标签页保存。人类预览使用一次性兑换码。切换预览会改变同一浏览器上下文在本测试站点的身份。要同时预览两个用户需分开浏览器上下文。
- 开发包构建时通过 `sdk/dev/host/DevHost.targets` 只给测试宿主加入独立的 Cookie 名和数据保护密钥目录。同一个临时根目录重载后保持不变。工作台日志显示加载结果和宿主告警类别，不转发原始凭据和请求体。

## 维护者构建

使用仓库前端指定的工具链和 .NET SDK。在仓库根目录执行以下命令。先在 Client 按锁文件安装依赖。分发前确保前端成品与当前源码对应。

```powershell
pnpm -C Client/roundTableMeeting exec tsc -b
pnpm -C Client/roundTableMeeting exec node --input-type=module -e "import {build} from 'vite'; await build({build:{license:true}})"
pnpm -C Client/roundTableMeeting exec node scripts/precompress-assets.mjs
Set-Location sdk/dev
npm ci
npm run assets
npm test
npm run test:browser
npm run test:installed
npm run test:platforms
npm run publish:dry-run
```

`npm run test:browser` 统一运行工作台、真实宿主和网页 SDK 的浏览器用例。`npm run assets` 从仓库生成干净的专用宿主、SDK、契约、模板和 MarketPack，并在检查资产后替换开发工具的生成目录。正式站点发布不导入 DevHost.targets。npm 包不携带作者工程、运行数据、工作台凭据或开发账号设置。正式分发前检查 npm 包文件清单与验包测试结果。

发行构建额外生成 WebUI 依赖许可清单。根据本次宿主发布的依赖表，从还原目录中复制 NuGet 元数据和原包提供的许可文件，统一放入 `assets/notices/`。正式发布前核对第三方许可。

## npm 分发

源码目录为私有构建工程。`npm run test:installed` 先执行 `npm run pack:all`，再从独立项目安装同一批归档。在仓库根目录的 `.local/roundtablemeeting-dev-<版本>/` 中生成主包及所有平台包。主包包含锁定同一版本的 `optionalDependencies`，不携带构建和发布脚本、原生库或预置头像库。

`src/native.ts` 维护 Node 平台与 .NET RID 的映射。Windows 支持 x64、ARM64、x86，macOS 支持 x64、ARM64。Linux 的 glibc 和 musl 对应不同的包，均提供 x64、ARM64、ARM 和 RISC-V 64，另有 glibc x86。这里只列出有配套原生库的组合，运行还需要目标平台具备相同架构的 Node 和 .NET SDK。macOS 在原始 `osx` 路径加载通用 SkiaSharp。缺少同版平台包时，诊断和启动给出提示，工具不会在运行时自行下载代码。

`npm run publish:dry-run` 只对生成的归档执行公开发布预演。实际发布时使用已验证的同一批归档，先发所有平台包并确认可从 npm 获取，再发主包。使用 `npm publish <归档路径> --access public --registry=https://registry.npmjs.org/`，不从源码目录直接发布。最后用空目录安装主包并运行 `npx roundtable-dev doctor` 和真实房间测试。

## 场景共享开发包

在主仓根目录使用 Node.js 24.20、Git、tar 和 .NET 10 SDK 运行 `node sdk/pack-scenes.mjs`，从受版本控制的组件、测试资源和编译后的 MarketPack、服务端 SDK 生成 .local/scene-packages/roundtable-scene-kit-0.1.0.tgz。独立工程只接收成品。发行更新时提升脚本中开发包版本，核对 SDK 版本及依赖，交付新归档和 SHA-512，消费方更新 vendor、package.json 和 pnpm-lock.yaml 后执行干净安装和联验。不要覆盖已交付版本。
