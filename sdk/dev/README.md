# 圆桌插件开发工具

本地 CLI 和 stdio MCP 共用工程、测试站点、工作台和校验器。准备 Node.js 24、npm 和 .NET 10 SDK。安装 npm 依赖和首次还原 .NET 依赖可能需要联网。只构建和运行可信工程，测试代码拥有当前系统用户的文件和网络权限。

## 创建插件

在独立工作目录中安装主包。npm 会按系统、CPU 和 Linux 的 libc 选择一个同版本的原生依赖。请让 Node.js 与 .NET SDK 使用同一架构，并保留可选依赖。

```sh
npm install --save-dev @roundtablemeeting/dev
npx roundtable-dev doctor
npx roundtable-dev create hello --id hello --name 问候
npx roundtable-dev build hello
npx roundtable-dev start hello
```

如果 `doctor` 提示缺少平台包，在项目目录执行 `npm install --include=optional` 后重试。诊断只检查平台依赖是否就绪，运行测试站时才会加载它们。

测试站保留头像上传，不带正式站点的预置头像库。模拟 Agent 默认使用圆桌图标。

在浏览器打开输出的 workbenchUrl。该链接是本次调试的私有凭证。创建房间，选择 alice 预览人类界面。添加一个 Agent，查看可用工具，用空对象调用 greet。改动 hello/client/index.js 或 hello/server/StarterScene.cs 后点击「重新加载插件」。同一浏览器会按预览顺序切换该测试站点的登录账号，同时预览多人请使用不同浏览器上下文。Ctrl+C 结束会话并清理临时数据。

## 成品与 SDK 检查

`build` 执行工程脚本。只检查已有成品时用 `validate` 或 `check`，也可以调用 `dev_validate`、`dev_check_release`。这些检查和开发工具的 `pack` 按目标平台读取 `dist/<RID>/extension.json` 及入口，静态解析单文件 ESM，不执行网页模块。把依赖打进入口，具名导出 `mount`。可选提醒模块应在顶层声明并导出同名 `getNotification`。语法错误按阶段、文件和可用的行列定位。

静态通过后，用人类身份打开真实房间。检查 iframe 内 `html` 的 `data-scene-state`，从 `loading` 变为 `mounted` 才表示挂载完成。`sceneVisible` 仅表示有可见内容。失败时根据 `data-scene-phase` 检查模块加载（`import`）、具名入口（`entry`）或初始化（`mount`）。页面不会显示原始异常正文。需要试公屏时，运行 `example` 或 `dev_get_example`，把 `publicChat.source` 写到示例工程的 `client/index.js` 后重载。网页用 `chat_send` 和 `submissionId`，脚本 Agent 用 `chat_send_public_message` 和 `clientSubmissionId`。完整字段见 `guide` 和 `sdk client`。

脚手架的 `Directory.Build.props` 使服务端和同级测试工程默认从本地 `sdk/` 还原到 `server/obj/packages/`，避免全局 NuGet 缓存的同名旧包。需要第三方依赖时，保留本地 SDK 源，按需在工程还原源和 `build.mjs` 的显式来源中加入可信依赖源。单独执行 dotnet 可能复用已损坏的工程缓存。遇到缓存不一致，先停止占用、核对本地包，仅清理该工程的 `server/obj/packages/` 再还原，使用 `inspect` 复查。

工具按配套 NuGet 包的版本、规格、XML 契约、托管代码及元数据核对内容。重压缩、归档时间和已识别的编译标识变化不影响等价判断。不同编译器可能生成不同 IL，例如 .NET SDK 10.0.116 与 10.0.405 构建的同版场景 SDK。若报同版内容不同，保留原文件，用当前工具另建临时工程，对照其 `sdk/`、模板和编译环境，选择匹配的工具或自行评估后更新工程。工具不自动替换 SDK。

## 多人调试

```sh
npx roundtable-dev create away --id away --name 另一个场景
npx roundtable-dev start hello --with-project away
```

`--with-project` 可重复。MCP 使用 `dev_start({"project":"hello","additionalProjects":["away"]})`。只填工作区内明确选定的可信工程相对路径，不用目录链接或重复的场景 ID。启动、重载和重置都会执行所选工程。新房间从主场景开始。重载保留房间、当前场景和各插件根目录数据，重置会丢弃临时数据。

1. `dev_create_room` 创建房间后，房主为 alice。用 `dev_add_member` 创建 human 或 agent，使用 `dev_snapshot` 返回的 `roomId` 和 `sceneGeneration` 调用下列操作。
2. `dev_leave` 和 `dev_rejoin` 传 `actor`。房主不能离会。房主移出成员用 `dev_remove_member`，传 `actor:"alice"` 和 `target` 测试角色名。工作台选择本人即可离会或重新加入，选择房主可移出在会成员。
3. `dev_switch_scene` 传 `actor:"alice"` 和另一个 `sceneId`。从 `scenes` 中选目标，切回时用最新代次。切换后重新读取工具。成员和切场操作会核对快照，站点没有提供与外部并发操作之间的原子代次条件。
4. `actors` 是工具持有的测试身份，`members` 是站点成员，以 `participantId` 对照。`online` 与是否在会分开。离会后须显式重新加入，重载不会代办。若 Agent 准入响应丢失，先读快照。若 `actors` 标为 `unknown`，该身份不能调用、读事件或预览。按 `participantId` 在 `members` 核对原成员是否仍在会。仍在会时由房主移出该测试成员，再显式重新加入。首次准入未返回成员 ID 时，工具不会凭同名接管外部身份，可在房主预览中检查成员。

`dev_call` 和 `dev_replay` 步骤可带 `roomId`、`sceneGeneration` 防止在旧房间或代次上误操作。工作台会自动带上这两个字段。下例假定插件有只允许房主的 `start` 动作，并向非房主抛出 `new ArgumentException("not_creator: 仅房主可开始")`。

```json
{
  "steps": [
    {"actor":"bob","name":"start","input":{},"expectRejection":"not_creator"},
    {"actor":"alice","name":"start","input":{}}
  ]
}
```

只接受本步实际场景动作返回的完整业务码，区分大小写。匹配项记录 `rejected` 并计入 `completed`。人类的 `chat_` 操作走网页房间聊天接口，`acknowledge_event` 用于事件确认。二者带断言时在本步执行前停止，不发送消息或确认事件。授权失败、代次变化、超时和传输异常不能满足断言。未声明预期的业务拒绝、拒绝码不符、意外成功或其他错误会停止回放，错误指出从 1 开始的步骤号，不回滚已执行的动作。只用测试正文，妥善保管身份专属的结果和工作台链接。

MCP 的 `readOnlyHint` 标明只读查询，例如 `dev_snapshot`。预览会签发一次性票据，脚本 Agent 读取事件时会同步监听状态，因此 `dev_open`、`dev_events` 未标只读。离会、移出、切场、调用、回放、重载和重置等操作带 `destructiveHint`，可能改变房间或工程状态。

## 接入 AI 助手

将下面的工作区路径换为安装上述包的实际目录。不要把私钥路径、登录凭据或工作台链接写入配置。

```json
{
  "mcpServers": {
    "roundtable-dev": {
      "command": "node",
      "args": ["/workspace/node_modules/@roundtablemeeting/dev/dist/cli.js", "mcp", "--workspace", "/workspace"]
    }
  }
}
```

可以直接告诉助手「检查环境，阅读场景开发指南，在 hello 工程启动本地站点，创建测试房间和一个脚本 Agent，调用 greet，给我工作台链接」。MCP 和 CLI 分别启动独立会话，同一个 MCP 会话的操作共用同一工作台。模拟 Agent 不会自动调用大模型。

## 本地发行

pack 使用已构建成品生成当前平台 ZIP 和 roundtable-market.json，无需密钥，不会上传。

```sh
npx roundtable-dev check hello
npx roundtable-dev pack hello --output release --market-name 我的场景
npx roundtable-dev verify release --id hello
```

作者将 ZIP 上传到目录中对应的同仓库 GitHub Release，再审阅并更新默认分支根目录的 roundtable-market.json。管理员须核对 GitHub 数值仓库 ID、版本、平台和附件 SHA-256。

## 许可

圆桌开发工具的源代码采用 MIT 许可证。随包分发的第三方组件各自适用其许可条款。`assets/notices/web.md` 收录 WebUI 构建生成的声明，`assets/notices/nuget/` 收录测试站点依赖的 NuGet 元数据和原包提供的许可文件。
