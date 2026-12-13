# 插件开发者工具实现

## 作者入口

[独立安装、MCP 配置及本地签名示例](../../../sdk/dev/README.md)随 npm 包分发。作者使用 Node.js 24、npm 和 .NET 10 SDK。包内提供模板、当前场景 SDK 本地 NuGet 包、前端类型声明、服务端 C# 契约源码、市场校验器和带 WebUI 的开发宿主。首次安装和构建可能要下载依赖。SDK 版本不匹配时使用与工程对应的工具包。

安装后运行 `npx roundtable-dev --help`。工作区默认取启动目录。AI 助手以 `node <安装目录>/node_modules/@roundtable/dev/dist/cli.js mcp --workspace <工作区>` 启动，工程路径相对该工作区。创建时目标目录必须不存在。一个示例流程如下。

| 顺序 | 调用 | 参数示例或用途 |
|---|---|---|
| 1 | dev_diagnose、dev_get_guide | 确认实际工作区、SDK、平台和开发流程 |
| 2 | dev_get_capabilities、dev_check_design | `{"capabilities":["actions","delivery"]}` 对照契约，返回测试建议和未识别能力 |
| 3 | dev_get_sdk、dev_get_example | 省略 symbol 查目录，传 client 或 ISceneExtension 读声明。示例含 greet 双端代码 |
| 4 | dev_create | `{"project":"hello","id":"hello","name":"问候"}` |
| 5 | dev_inspect、dev_build、dev_validate | `{"project":"hello"}`。构建和校验可另传 platform。构建直接执行工程的 build.mjs，校验只读成品 |
| 6 | dev_start | `{"project":"hello"}`，构建本机版后获取私有工作台链接 |
| 7 | dev_create_room、dev_add_member | 依次传 `{"name":"测试"}` 和 `{"kind":"agent","name":"小智"}`。首位人类为 alice，其他人类使用 human |
| 8 | dev_list_tools、dev_call | 先传 `{"actor":"小智"}`，再传 `{"actor":"小智","name":"greet","input":{}}` |
| 9 | dev_events、dev_snapshot、dev_replay | 按 actor 查看事件。快照反映当前房间、代次和成员。回放的 steps 数组每项同 dev_call 参数 |
| 10 | dev_open、dev_logs、dev_reload | 传人类 actor 生成一次性房间链接。查询诊断或重新构建同一场景 ID 并恢复身份 |
| 11 | dev_reset、dev_stop | 重置需要 `{"confirm":true}`。停止或正常结束会话会清理临时数据，不删除工程 |
| 12 | dev_check_release、dev_release_guide、dev_verify | 先检查成品，按指引由作者在本地使用 CLI 签名，最后传 `{"directory":"release","id":"hello"}` 验签 |

## 执行路径

- `sdk/dev/src/cli.ts` 和 `mcp.ts` 分别解析命令、注册 stdio 工具。会话在 `session.ts` 串行执行命令。命令行 start 与不同 MCP 进程互不共享测试实例。
- `project.ts` 与仓库市场 CLI 共用 `sdk/market/scaffold.mjs`。构建时生成 `dist/<RID>`。预检使用 MarketPack 的 validate，复用发行时的文件检查、压缩和接收端校验，无需私钥。pack 和 keygen 只由本地 CLI 提供。发布与订阅按[市场协议](../013-插件市场/impl.md)进行。
- `host.ts` 创建系统临时目录，复制站点和本机成品，使用临时密码并绑定回环地址。宿主按现有机制加载部署者管理的本地插件。服务端脚本未做操作系统权限隔离。编译失败时旧宿主继续运行。重载时停止测试进程，保留原扩展目录，将业务数据复制到候选版本，加载和重连失败时恢复原扩展目录。调试重启会断开现有连接，必要时刷新预览。测试期间只保留当前房间的模拟身份。
- `actors.ts` 使用网页登录态执行人类动作，使用原站点 MCP 的 scene_tools 和 scene_call 调用 Agent 动作。人类接口无工具枚举，需按前端操作名调用。Agent 事件只取当前待交付项，调用 acknowledge_event 并传 eventId 后才确认。工作台回放不替代模型判断。要验证真实模型行为，在人类预览房间中按现有流程邀请同机 Agent。
- `workbench.ts` 只开放本地调试接口。工作台入口凭据通过地址片段传递，页面移除片段并在当前标签页保存。人类预览使用一次性兑换码。切换预览会改变同一浏览器上下文在本测试站点的身份。要同时预览两个用户需分开浏览器上下文。
- 开发包构建时通过 `sdk/dev/host/DevHost.targets` 只给测试宿主加入独立的 Cookie 名和数据保护密钥目录。同一个临时根目录重载后保持不变。工作台日志显示加载结果和宿主告警类别，不转发原始凭据和请求体。

## 维护者构建

使用仓库前端指定的工具链和 .NET SDK。在仓库根目录执行以下命令。先在 Client 按锁文件安装依赖。分发前确保前端成品与当前源码对应。

```powershell
pnpm -C Client/roundTableMeeting build
Set-Location sdk/dev
npm ci
npm run assets
npm test
npm run test:browser
npm run test:installed
npm pack
```

`npm run assets` 从仓库生成干净的专用宿主、SDK、契约、模板和 MarketPack，并在检查资产后替换开发工具的生成目录。正式站点发布不导入 DevHost.targets。npm 包不携带作者工程、运行数据、工作台凭据或开发账号设置。正式分发前检查 npm 包文件清单与签名测试结果。
